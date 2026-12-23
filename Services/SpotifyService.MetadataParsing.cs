using System.Text.Json;
using SpotGet.Models;

namespace SpotGet.Services;

public partial class SpotifyService
{
    private static string GetPathfinderArtists(JsonElement track)
    {
        if (!TryGetProperty(track, "artists", out var artists) ||
            !TryGetProperty(artists, "items", out var items) || items.ValueKind != JsonValueKind.Array)
            return "Unknown artist";

        var names = new List<string>();
        foreach (var artist in items.EnumerateArray())
        {
            if (TryGetProperty(artist, "profile", out var profile) &&
                GetString(profile, "name") is { Length: > 0 } name)
                names.Add(name);
        }

        return names.Count > 0 ? string.Join(", ", names) : "Unknown artist";
    }

    private static JsonElement? FindTrackList(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (property.NameEquals("trackList") && property.Value.ValueKind == JsonValueKind.Array)
                    return property.Value;
                var nested = FindTrackList(property.Value);
                if (nested is not null) return nested;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var nested = FindTrackList(item);
                if (nested is not null) return nested;
            }
        }

        return null;
    }

    private static JsonElement FindEntity(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (TryGetProperty(element, "entity", out var entity) && entity.ValueKind == JsonValueKind.Object)
                return entity;
            foreach (var property in element.EnumerateObject())
            {
                var found = FindEntity(property.Value);
                if (found.ValueKind == JsonValueKind.Object) return found;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var found = FindEntity(item);
                if (found.ValueKind == JsonValueKind.Object) return found;
            }
        }

        return default;
    }

    private static bool TryGetProperty(JsonElement element, string name, out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string? GetString(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetProperty(element, name, out var value) && value.ValueKind == JsonValueKind.String)
                return value.GetString();
        }
        return null;
    }

    private static List<SpotArtistDto> GetCreatorInfos(JsonElement entity)
    {
        var creators = new List<SpotArtistDto>();
        foreach (var propertyName in new[] { "authors", "author", "owner", "owners", "ownerV2", "creator", "creators", "createdBy" })
        {
            if (!TryGetProperty(entity, propertyName, out var value))
                continue;

            AddCreatorInfos(value, creators);
        }

        // Spotify embeds user playlists in `subtitle`, while `authors` may be null.
        if (creators.Count == 0)
        {
            var subtitle = GetString(entity, "subtitle");
            if (!string.IsNullOrWhiteSpace(subtitle))
                creators.Add(new SpotArtistDto { Name = subtitle });
        }

        return creators
            .DistinctBy(creator => creator.SpotifyUrl.Length > 0 ? creator.SpotifyUrl : creator.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static void AddCreatorInfos(JsonElement value, List<SpotArtistDto> creators)
    {
        if (value.ValueKind == JsonValueKind.String)
        {
            var creatorName = value.GetString();
            if (!string.IsNullOrWhiteSpace(creatorName))
                creators.Add(new SpotArtistDto { Name = creatorName });
            return;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
                AddCreatorInfos(item, creators);
            return;
        }

        if (value.ValueKind != JsonValueKind.Object)
            return;

        var name = GetString(value, "display_name", "displayName", "name", "username");
        if (!string.IsNullOrWhiteSpace(name))
        {
            var uri = GetString(value, "uri", "url", "href", "spotifyUrl");
            if (string.IsNullOrWhiteSpace(uri))
            {
                var id = GetString(value, "id");
                if (!string.IsNullOrWhiteSpace(id))
                    uri = $"https://open.spotify.com/user/{id}";
            }
            else if (uri.StartsWith("spotify:user:", StringComparison.OrdinalIgnoreCase))
            {
                uri = $"https://open.spotify.com/user/{uri["spotify:user:".Length..]}";
            }
            else if (uri.StartsWith('/'))
            {
                uri = $"https://open.spotify.com{uri}";
            }

            creators.Add(new SpotArtistDto
            {
                Name = name,
                AvatarUrl = FindCoverUrl(value),
                SpotifyUrl = uri ?? string.Empty
            });
            return;
        }

        foreach (var wrapperName in new[] { "data", "user", "owner", "creator" })
        {
            if (TryGetProperty(value, wrapperName, out var nested))
                AddCreatorInfos(nested, creators);
        }
    }

    private static string GetArtists(JsonElement track)
    {
        if (TryGetProperty(track, "artists", out var artists) && artists.ValueKind == JsonValueKind.Array)
        {
            var names = artists.EnumerateArray()
                .Select(artist => GetString(artist, "name", "title"))
                .Where(name => !string.IsNullOrWhiteSpace(name));
            var joined = string.Join(", ", names);
            if (!string.IsNullOrWhiteSpace(joined)) return joined;
        }

        return GetString(track, "subtitle", "artist") ?? "Unknown artist";
    }

    private static string GetAlbumName(JsonElement track)
    {
        var directName = GetString(track, "albumName", "albumTitle");
        if (!string.IsNullOrWhiteSpace(directName)) return directName;

        if (TryGetProperty(track, "album", out var album))
            return GetString(album, "name", "title") ?? string.Empty;
        if (TryGetProperty(track, "albumOfTrack", out var albumOfTrack))
            return GetString(albumOfTrack, "name", "title") ?? string.Empty;
        return string.Empty;
    }

    private static uint GetUInt32(JsonElement element, params string[] names)
    {
        foreach (var name in names)
        {
            if (TryGetProperty(element, name, out var value) && value.TryGetUInt32(out var number))
                return number;
        }
        return 0;
    }

    private static string? FindCoverUrl(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (TryGetProperty(element, "coverArt", out var coverArt))
            {
                if (TryGetProperty(coverArt, "sources", out var sources) && sources.ValueKind == JsonValueKind.Array && sources.GetArrayLength() > 0)
                    return GetString(sources[0], "url");
            }
            if (TryGetProperty(element, "images", out var images) && images.ValueKind == JsonValueKind.Array && images.GetArrayLength() > 0)
                return GetString(images[0], "url");

            foreach (var property in element.EnumerateObject())
            {
                var url = FindCoverUrl(property.Value);
                if (!string.IsNullOrWhiteSpace(url)) return url;
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var url = FindCoverUrl(item);
                if (!string.IsNullOrWhiteSpace(url)) return url;
            }
        }
        return null;
    }

    private static int GetDurationMs(JsonElement track)
    {
        if (TryGetProperty(track, "duration_ms", out var milliseconds) && milliseconds.TryGetInt32(out var ms))
            return ms;
        if (TryGetProperty(track, "trackDuration", out var trackDuration) &&
            TryGetProperty(trackDuration, "totalMilliseconds", out var trackMilliseconds) &&
            trackMilliseconds.TryGetInt32(out var trackMs))
            return trackMs;
        if (TryGetProperty(track, "duration", out var duration))
        {
            if (duration.ValueKind == JsonValueKind.Number && duration.TryGetInt32(out var durationNumber))
                return durationNumber;
            if (TryGetProperty(duration, "totalMilliseconds", out var totalMs) && totalMs.TryGetInt32(out var total))
                return total;
        }
        return 0;
    }

    // Helpers

    /// <summary>
    /// Витягує Track ID із посилання. Підтримує формати:
    ///   • https://open.spotify.com/track/6rqhFgbbKwnb9MLmUQDhG6
    ///   • https://open.spotify.com/track/6rqhFgbbKwnb9MLmUQDhG6?si=...
    ///   • spotify:track:6rqhFgbbKwnb9MLmUQDhG6
    /// </summary>
    private static string ParseTrackId(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            throw new ArgumentException("Spotify URL не може бути порожнім.");

        var match = SpotifyTrackIdRegex().Match(url);
        if (!match.Success)
            throw new ArgumentException(
                $"Не вдалося розпізнати Spotify Track ID у посиланні: {url}");

        return match.Groups[1].Value;
    }
}
