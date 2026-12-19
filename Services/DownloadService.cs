using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using SpotGet.Models;

namespace SpotGet.Services;

public interface IDownloadService
{
    /// <summary>
    /// Знаходить трек на YouTube, завантажує його, конвертує у вибраний формат та додає метадані.
    /// Повертає шлях до тимчасового файлу.
    /// </summary>
    Task<string> DownloadAndTagTrackAsync(SpotTrackDto track, AudioFormatInfo? format = null, CancellationToken cancellationToken = default);
}

public class YtDlpDownloadService : IDownloadService
{
    private readonly HttpClient _httpClient;
    private readonly ILogger<YtDlpDownloadService> _logger;

    public YtDlpDownloadService(HttpClient httpClient, ILogger<YtDlpDownloadService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<string> DownloadAndTagTrackAsync(SpotTrackDto track, AudioFormatInfo? format = null, CancellationToken cancellationToken = default)
    {
        var outputFormat = format ?? AudioFormatInfo.Mp3;
        var searchQuery = $"{track.Artist} - {track.Title}";
        _logger.LogInformation("Шукаємо на YouTube через yt-dlp ({Format}): {Query}", outputFormat.Label, searchQuery);

        // Створюємо тимчасову директорію для завантаження
        var tempDir = Path.Combine(Path.GetTempPath(), $"spotget_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        var outputTemplate = Path.Combine(tempDir, "audio.%(ext)s");
        var expectedOutput = Path.Combine(tempDir, $"audio.{outputFormat.Extension}");
        string? tempCookiesDir = null;
        string? tempCookiesPath = null;

        try
        {
            var cookiesPath = Environment.GetEnvironmentVariable("YTDLP_COOKIES_PATH")
                              ?? "/app/data/cookies.txt";

            // Перевіряємо, що шлях існує і це файл (а не папку, яку міг створити Docker) та файл не порожній
            var hasCookies = File.Exists(cookiesPath) 
                             && !Directory.Exists(cookiesPath) 
                             && new FileInfo(cookiesPath).Length > 0;
            var downloadCookiesPath = hasCookies ? cookiesPath : null;

            // Try candidates in duration order. A failed video should not stop the track download.
            cancellationToken.ThrowIfCancellationRequested();
            var candidateUrls = await FindYoutubeMatchesAsync(searchQuery, track, cancellationToken);
            if (candidateUrls.Count == 0)
                candidateUrls.Add($"ytsearch1:{searchQuery}");

            async Task<(int ExitCode, string Stdout, string Stderr)> DownloadCandidateAsync(string videoUrl)
            {
                var candidateArgs = BuildYtDlpArgs(videoUrl, outputTemplate, outputFormat, cookiesPath: null);
                _logger.LogInformation("Завантажуємо YouTube-кандидат без cookies ({Format}): {VideoUrl}", outputFormat.Label, videoUrl);

                var result = await RunProcessAsync("yt-dlp", candidateArgs, timeoutSeconds: 120, cancellationToken);
                if (result.ExitCode != 0 && IsTransientNetworkError(result.Stderr))
                {
                    _logger.LogWarning("Тимчасова помилка мережі для YouTube-кандидата. Повторюємо через 2 секунди.");
                    await Task.Delay(TimeSpan.FromSeconds(2), cancellationToken);
                    result = await RunProcessAsync("yt-dlp", candidateArgs, timeoutSeconds: 120, cancellationToken);
                }

                if (result.ExitCode != 0 && downloadCookiesPath is not null && IsYoutubeAuthenticationError(result.Stderr))
                {
                    if (tempCookiesPath is null)
                    {
                        var cookiesDir = Path.Combine(Path.GetTempPath(), $"spotget_cookies_{Guid.NewGuid():N}");
                        var cookiesCopy = Path.Combine(cookiesDir, "cookies.txt");
                        try
                        {
                            Directory.CreateDirectory(cookiesDir);
                            File.Copy(downloadCookiesPath, cookiesCopy, overwrite: true);
                            if (!OperatingSystem.IsWindows())
                                File.SetUnixFileMode(cookiesCopy, UnixFileMode.UserRead | UnixFileMode.UserWrite);
                            tempCookiesDir = cookiesDir;
                            tempCookiesPath = cookiesCopy;
                        }
                        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
                        {
                            try { if (Directory.Exists(cookiesDir)) Directory.Delete(cookiesDir, true); } catch { /* ignore */ }
                            _logger.LogWarning(ex, "Не вдалося прочитати або скопіювати cookies файл {CookiesPath}. Перевірте права доступу для UID 10001.", downloadCookiesPath);
                            return result;
                        }
                    }

                    _logger.LogWarning("YouTube вимагає авторизацію. Повторюємо кандидата з ізольованою копією cookies.");
                    foreach (var file in Directory.GetFiles(tempDir)) File.Delete(file);
                    candidateArgs = BuildYtDlpArgs(videoUrl, outputTemplate, outputFormat, tempCookiesPath);
                    result = await RunProcessAsync("yt-dlp", candidateArgs, timeoutSeconds: 120, cancellationToken);
                }

                return result;
            }

            var exitCode = 1;
            var stdout = string.Empty;
            var stderr = string.Empty;
            var downloadSucceeded = false;

            for (var candidateIndex = 0; candidateIndex < candidateUrls.Count; candidateIndex++)
            {
                if (candidateIndex > 0)
                    foreach (var file in Directory.GetFiles(tempDir)) File.Delete(file);

                (exitCode, stdout, stderr) = await DownloadCandidateAsync(candidateUrls[candidateIndex]);
                downloadSucceeded = exitCode == 0 && Directory.GetFiles(tempDir).Length > 0;
                if (downloadSucceeded)
                    break;

                _logger.LogWarning("YouTube-кандидат {CandidateNumber} не створив аудіофайл для {Track}: {Stderr}",
                    candidateIndex + 1, $"{track.Artist} - {track.Title}", stderr);
            }

            // Try a differently ordered search once all duration-ranked candidates have failed.
            if (!downloadSucceeded)
            {
                foreach (var file in Directory.GetFiles(tempDir)) File.Delete(file);
                var fallbackQuery = $"{track.Title} {track.Artist}";
                _logger.LogWarning("Кандидати yt-dlp не спрацювали для {Track}; пробуємо пошук у зворотному порядку.",
                    $"{track.Artist} - {track.Title}");
                (exitCode, stdout, stderr) = await DownloadCandidateAsync($"ytsearch1:{fallbackQuery}");
                downloadSucceeded = exitCode == 0 && Directory.GetFiles(tempDir).Length > 0;
            }

            if (exitCode != 0)
            {
                _logger.LogError("yt-dlp завершився з кодом {ExitCode}. stderr: {Stderr}", exitCode, stderr);

                // Формуємо зрозуміле повідомлення для користувача
                if (stderr.Contains("Sign in to confirm", StringComparison.OrdinalIgnoreCase))
                    throw new Exception("YouTube тимчасово блокує завантаження з цього сервера. Спробуйте пізніше або зверніться до адміністратора для оновлення cookies.");
                if (stderr.Contains("No video results", StringComparison.OrdinalIgnoreCase) ||
                    stderr.Contains("no results", StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Не вдалося знайти трек \"{track.Artist} - {track.Title}\" на YouTube.");

                throw new Exception($"Не вдалося завантажити трек. Помилка yt-dlp (код {exitCode}).");
            }

            // Перевіряємо чи файл створився
            if (!File.Exists(expectedOutput))
            {
                // Можливо файл має інше розширення, шукаємо будь-який аудіофайл
                var files = Directory.GetFiles(tempDir);
                _logger.LogWarning("Очікуваний файл {Expected} не знайдений. Файли в директорії: {Files}",
                    expectedOutput, string.Join(", ", files));

                if (files.Length == 0)
                    throw new Exception($"YouTube не повернув аудіофайл для треку \"{track.Artist} - {track.Title}\".");

                expectedOutput = files[0];
            }

            _logger.LogInformation("Аудіо завантажено: {Path}", expectedOutput);

            // Додаємо метадані та обкладинку
            _logger.LogInformation("Додавання тегів для {Title} ({Format})", track.Title, outputFormat.Label);
            await AddTagsAsync(expectedOutput, track, outputFormat, cancellationToken);

            return expectedOutput;
        }
        catch
        {
            // При помилці очищаємо тимчасову директорію
            try { Directory.Delete(tempDir, true); } catch { /* ignore */ }
            throw;
        }
        finally
        {
            if (tempCookiesDir is not null)
                try { Directory.Delete(tempCookiesDir, true); } catch { /* ignore */ }
        }
    }

    /// <summary>
    /// Шукає кілька відео-кандидатів і вибирає результат із найближчою тривалістю.
    /// </summary>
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
    private static List<string> BuildYtDlpArgs(string videoUrl, string outputTemplate, AudioFormatInfo format, string? cookiesPath)
    {
        var args = new List<string>
        {
            videoUrl,
            "-x",                          // Витягнути тільки аудіо
            "--audio-format", format.Id,   // Конвертувати у вибраний формат (mp3, flac, wav)
        };

        if (format.Id == "mp3")
        {
            args.AddRange(new[] { "--audio-quality", "0" }); // Найкраща VBR-якість для MP3
        }

        args.AddRange(new[]
        {
            "--no-playlist",               // Без плейлистів
            "--js-runtimes", "deno",       // Використовувати Deno для розв'язання EJS/n-sig челенджів
            "--extractor-args", GetYoutubeExtractorArgs(cookiesPath),
            "--user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36",
            "--socket-timeout", "30",
            "--retries", "3",
            "-o", outputTemplate
        });

        if (cookiesPath != null)
            args.AddRange(new[] { "--cookies", cookiesPath });

        return args;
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

    private static string GetYoutubeExtractorArgs(string? cookiesPath) => cookiesPath is null
        ? "youtube:player-client=android,mweb,web_safari,web_embedded"
        : "youtube:player-client=mweb,web_safari,web_embedded";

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

    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunProcessAsync(
        string fileName, List<string> arguments, int timeoutSeconds = 60, CancellationToken cancellationToken = default)
    {
        using var process = new Process();
        process.StartInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = System.Text.Encoding.UTF8,
            StandardErrorEncoding = System.Text.Encoding.UTF8
        };

        process.StartInfo.EnvironmentVariables["PYTHONUTF8"] = "1";
        process.StartInfo.EnvironmentVariables["LANG"] = "C.UTF-8";
        process.StartInfo.EnvironmentVariables["LC_ALL"] = "C.UTF-8";

        // Передаємо кожен аргумент окремо через ArgumentList —
        // це коректно працює на Linux без проблем з екрануванням
        foreach (var arg in arguments)
        {
            process.StartInfo.ArgumentList.Add(arg);
        }

        process.Start();

        // Читаємо stdout та stderr асинхронно, щоб уникнути дедлоків
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();

        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            await process.WaitForExitAsync(cts.Token);
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
            cancellationToken.ThrowIfCancellationRequested();
            throw new TimeoutException($"yt-dlp не завершився за {timeoutSeconds} секунд.");
        }

        var stdout = await stdoutTask;
        var stderr = await stderrTask;

        return (process.ExitCode, stdout, stderr);
    }
}
