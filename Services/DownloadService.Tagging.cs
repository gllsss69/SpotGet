using SpotGet.Models;

namespace SpotGet.Services;

public partial class YtDlpDownloadService
{
    private async Task AddTagsAsync(string filePath, SpotTrackDto track, AudioFormatInfo format, CancellationToken cancellationToken)
    {
        try
        {
            using var file = TagLib.File.Create(filePath);

            file.Tag.Title = track.Title;
            file.Tag.Performers = new[] { track.Artist };
            file.Tag.AlbumArtists = new[] { track.Artist };
            file.Tag.Track = track.TrackNumber;
            file.Tag.TrackCount = track.TrackCount;
            if (!string.IsNullOrWhiteSpace(track.Album))
            {
                file.Tag.Album = track.Album;
            }

            if (!string.IsNullOrEmpty(track.CoverUrl))
            {
                try
                {
                    if (!Uri.TryCreate(track.CoverUrl, UriKind.Absolute, out var coverUri) || !IsSpotifyImageUri(coverUri))
                        throw new InvalidOperationException("URL обкладинки не належить CDN Spotify.");

                    using var coverResponse = await _httpClient.GetAsync(coverUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                    coverResponse.EnsureSuccessStatusCode();
                    const int maxCoverBytes = 15 * 1024 * 1024;
                    if (coverResponse.Content.Headers.ContentLength > maxCoverBytes)
                        throw new InvalidOperationException("Завелика обкладинка.");
                    await using var coverStream = await coverResponse.Content.ReadAsStreamAsync(cancellationToken);
                    using var coverBuffer = new MemoryStream();
                    var chunk = new byte[81920];
                    int read;
                    while ((read = await coverStream.ReadAsync(chunk, cancellationToken)) > 0)
                    {
                        if (coverBuffer.Length + read > maxCoverBytes)
                            throw new InvalidOperationException("Завелика обкладинка.");
                        await coverBuffer.WriteAsync(chunk.AsMemory(0, read), cancellationToken);
                    }
                    var coverBytes = coverBuffer.ToArray();
                    var mimeType = GetImageMimeType(coverResponse.Content.Headers.ContentType?.MediaType, coverBytes);
                    if (mimeType is null)
                    {
                        _logger.LogWarning("Обкладинка має непідтримуваний формат: {ContentType}",
                            coverResponse.Content.Headers.ContentType?.MediaType ?? "unknown");
                    }
                    else
                    {
                        var picture = new TagLib.Picture(new TagLib.ByteVector(coverBytes))
                        {
                            Type = TagLib.PictureType.FrontCover,
                            Description = "Cover",
                            MimeType = mimeType
                        };
                        file.Tag.Pictures = new TagLib.IPicture[] { picture };
                    }
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Не вдалося завантажити обкладинку для тегів");
                }
            }
            else
            {
                _logger.LogWarning("Для треку {Title} немає URL обкладинки", track.Title);
            }

            file.Save();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is TagLib.CorruptFileException or TagLib.UnsupportedFormatException)
        {
            _logger.LogWarning(ex, "Не вдалося записати метадані у файл формату {Format} для {Title}", format.Label, track.Title);
        }
    }

    private static bool IsSpotifyImageUri(Uri uri)
    {
        var host = uri.Host;
        var isSpotifyCdn = host.Equals("i.scdn.co", StringComparison.OrdinalIgnoreCase) ||
                           host.EndsWith(".scdn.co", StringComparison.OrdinalIgnoreCase) ||
                           host.Equals("spotifycdn.com", StringComparison.OrdinalIgnoreCase) ||
                           host.EndsWith(".spotifycdn.com", StringComparison.OrdinalIgnoreCase);
        return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort &&
               string.IsNullOrEmpty(uri.UserInfo) && isSpotifyCdn;
    }

    private static string? GetImageMimeType(string? contentType, byte[] bytes)
    {
        if (contentType is not null && contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return contentType.Equals("image/jpg", StringComparison.OrdinalIgnoreCase)
                ? "image/jpeg"
                : contentType;
        }

        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return "image/jpeg";
        if (bytes.Length >= 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return "image/png";
        if (bytes.Length >= 12 && bytes[0] == 'R' && bytes[1] == 'I' && bytes[2] == 'F' && bytes[3] == 'F' &&
            bytes[8] == 'W' && bytes[9] == 'E' && bytes[10] == 'B' && bytes[11] == 'P')
            return "image/webp";
        return null;
    }
}
