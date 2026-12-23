using System.Text.Json;
using SpotGet.Models;

namespace SpotGet.Services;

public partial class YtDlpDownloadService
{
    private async Task<List<string>> FindYoutubeMatchesAsync(string searchQuery, SpotTrackDto track, CancellationToken cancellationToken)
    {
        var args = BuildYtDlpSearchArgs(searchQuery, cookiesPath: null);

        var (exitCode, stdout, stderr) = await RunProcessAsync("yt-dlp", args, timeoutSeconds: 120, cancellationToken);
        if (exitCode != 0 && IsTransientNetworkError(stderr))
        {
            _logger.LogWarning("Тимчасова мережева помилка під час пошуку YouTube. Повторюємо через 2 секунди.");
            await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
            (exitCode, stdout, stderr) = await RunProcessAsync("yt-dlp", args, timeoutSeconds: 120, cancellationToken);
        }

        if (exitCode != 0)
        {
            _logger.LogWarning("Не вдалося отримати результати пошуку YouTube (код {ExitCode}); беремо перший результат звичайним пошуком. stderr: {Stderr}",
                exitCode, stderr);
            return [];
        }

        try
        {
            using var document = JsonDocument.Parse(stdout);
            var root = document.RootElement;
            var entries = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("entries", out var items)
                ? items
                : default;
            var candidates = new List<(string Url, string Title, int? Duration)>();

            void AddCandidate(JsonElement item)
            {
                if (item.ValueKind != JsonValueKind.Object)
                    return;

                var url = GetString(item, "webpage_url") ?? GetString(item, "original_url");
                var id = GetString(item, "id");
                if (string.IsNullOrWhiteSpace(url) && !string.IsNullOrWhiteSpace(id))
                    url = $"https://www.youtube.com/watch?v={Uri.EscapeDataString(id)}";
                if (string.IsNullOrWhiteSpace(url))
                    return;

                if (!Uri.TryCreate(url, UriKind.Absolute, out var videoUri) || !IsYoutubeVideoUri(videoUri))
                    return;

                int? duration = null;
                if (item.TryGetProperty("duration", out var durationValue) &&
                    durationValue.ValueKind == JsonValueKind.Number && durationValue.TryGetDouble(out var seconds) &&
                    seconds > 0)
                    duration = (int)Math.Round(seconds);

                candidates.Add((url, GetString(item, "title") ?? "(назва недоступна)", duration));
            }

            if (entries.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in entries.EnumerateArray())
                    AddCandidate(item);
            }
            else
            {
                AddCandidate(root);
            }

            if (candidates.Count == 0)
            {
                _logger.LogWarning("yt-dlp не повернув придатних кандидатів; беремо перший результат пошуку.");
                return [];
            }

            var orderedCandidates = track.DurationMs > 0
                ? candidates.OrderBy(candidate => candidate.Duration.HasValue
                    ? Math.Abs(candidate.Duration.Value - track.DurationMs / 1000d)
                    : double.MaxValue).ToList()
                : candidates;
            var selected = orderedCandidates[0];

            if (track.DurationMs > 0 && selected.Duration.HasValue)
            {
                var difference = Math.Abs(selected.Duration.Value - track.DurationMs / 1000d);
                var tolerance = Math.Max(15, track.DurationMs / 1000d * 0.05);
                if (difference > tolerance)
                    _logger.LogWarning("Найкращий збіг за довжиною все одно відрізняється на {DifferenceSeconds:F0} с: Spotify={SpotifySeconds:F0} с, YouTube={YoutubeSeconds} с, {Title}",
                        difference, track.DurationMs / 1000d, selected.Duration, selected.Title);
                else
                    _logger.LogInformation("Вибрано YouTube-результат за довжиною: Spotify={SpotifySeconds:F0} с, YouTube={YoutubeSeconds} с, {Title}",
                        track.DurationMs / 1000d, selected.Duration, selected.Title);
            }
            else
            {
                _logger.LogWarning("Тривалість кандидатів або Spotify відсутня; беремо перший результат: {Title}", selected.Title);
            }

            return orderedCandidates.Select(candidate => candidate.Url).ToList();
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "Не вдалося розібрати результати пошуку yt-dlp; беремо перший результат звичайним пошуком.");
            return [];
        }
    }

    private static List<string> BuildYtDlpSearchArgs(string searchQuery, string? cookiesPath)
    {
        var args = new List<string>
        {
            "--flat-playlist",
            "--dump-single-json",
            "--skip-download",
            "--playlist-end", "5",
            "--js-runtimes", "deno",
            "--extractor-args", GetYoutubeExtractorArgs(cookiesPath),
            "--user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "--socket-timeout", "30",
            "--retries", "3",
            $"ytsearch5:{searchQuery}"
        };

        if (cookiesPath is not null)
            args.AddRange(new[] { "--cookies", cookiesPath });

        return args;
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    /// <summary>
    /// Аргументи для завантаження вибраного відео.
    /// </summary>
    private static List<string> BuildYtDlpArgs(string videoUrl, string outputTemplate, AudioFormatInfo format, AudioQualityInfo quality, string? cookiesPath)
    {
        var args = new List<string>
        {
            videoUrl,
            "-x",                          // Витягнути тільки аудіо
            "--audio-format", format.Id,   // Конвертувати у вибраний формат (mp3, flac, wav)
        };

        if (format.Id == "mp3")
        {
            args.AddRange(new[] { "--audio-quality", $"{quality.Kbps}K" });
        }

        args.AddRange(new[]
        {
            "--no-playlist",               // Без плейлистів
            "--js-runtimes", "deno",       // Використовувати Deno для розв'язання EJS/n-sig челенджів
            "--extractor-args", GetYoutubeExtractorArgs(cookiesPath),
            "--user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "--socket-timeout", "30",
            "--retries", "3",
            "--max-filesize", "100M",
            "-o", outputTemplate
        });

        if (cookiesPath != null)
            args.AddRange(new[] { "--cookies", cookiesPath });

        return args;
    }

    private static void EnsureSufficientDiskSpace()
    {
        var tempRoot = Path.GetPathRoot(Path.GetTempPath()) ?? "/";
        if (new DriveInfo(tempRoot).AvailableFreeSpace < MinimumFreeDiskBytes)
            throw new IOException("На сервері мало вільного місця. Завантаження тимчасово призупинені.");
    }

    private static async Task EnsureOutputFormatAsync(string filePath, AudioFormatInfo format, CancellationToken cancellationToken)
    {
        var probeArgs = new List<string>
        {
            "-v", "error",
            "-select_streams", "a:0",
            "-show_entries", "stream=codec_name",
            "-show_entries", "format=format_name",
            "-of", "json",
            filePath
        };
        var (exitCode, stdout, stderr) = await RunProcessAsync("ffprobe", probeArgs, timeoutSeconds: 15, cancellationToken);
        if (exitCode != 0)
            throw new InvalidOperationException($"Не вдалося перевірити вихідний формат аудіо: {stderr}");

        using var document = JsonDocument.Parse(stdout);
        var root = document.RootElement;
        var codec = root.TryGetProperty("streams", out var streams) && streams.GetArrayLength() > 0 &&
                    streams[0].TryGetProperty("codec_name", out var codecName)
            ? codecName.GetString()
            : null;
        var container = root.TryGetProperty("format", out var mediaFormat) &&
                        mediaFormat.TryGetProperty("format_name", out var formatName)
            ? formatName.GetString()
            : null;

        var isExpectedFormat = format.Id switch
        {
            "mp3" => codec == "mp3" && container?.Split(',').Contains("mp3", StringComparer.Ordinal) == true,
            "flac" => codec == "flac" && container?.Split(',').Contains("flac", StringComparer.Ordinal) == true,
            "wav" => codec?.StartsWith("pcm_", StringComparison.Ordinal) == true &&
                     container?.Split(',').Contains("wav", StringComparer.Ordinal) == true,
            _ => false
        };

        if (!isExpectedFormat)
            throw new InvalidOperationException($"Отриманий файл не є аудіо у форматі {format.Label}.");
    }

    private static bool IsYoutubeAuthenticationError(string stderr) =>
        stderr.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("LOGIN_REQUIRED", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("authentication required", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("confirm your age", StringComparison.OrdinalIgnoreCase);

    private static bool IsTransientNetworkError(string stderr) =>
        stderr.Contains("HTTP Error 429", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("HTTP Error 5", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("temporarily unavailable", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("connection reset", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("timed out", StringComparison.OrdinalIgnoreCase) ||
        stderr.Contains("temporary failure", StringComparison.OrdinalIgnoreCase);

    private static bool IsYoutubeVideoUri(Uri uri) =>
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.IsDefaultPort &&
        string.IsNullOrEmpty(uri.UserInfo) &&
        (uri.Host.Equals("youtu.be", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.Equals("youtube.com", StringComparison.OrdinalIgnoreCase) ||
         uri.Host.EndsWith(".youtube.com", StringComparison.OrdinalIgnoreCase));

    private static string GetYoutubeExtractorArgs(string? cookiesPath) => cookiesPath is null
        ? "youtube:player-client=android,mweb,web_safari,web_embedded"
        : "youtube:player-client=mweb,web_safari,web_embedded";
}
