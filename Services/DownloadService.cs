using System.IO;
using System.Net.Http;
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
    Task<string> DownloadAndTagTrackAsync(SpotTrackDto track, AudioFormatInfo? format = null, CancellationToken cancellationToken = default, AudioQualityInfo? quality = null);
}

public partial class YtDlpDownloadService : IDownloadService
{
    private const long MinimumFreeDiskBytes = 4L * 1024 * 1024 * 1024;
    private const long MaxTrackFileBytes = 100L * 1024 * 1024;
    private readonly HttpClient _httpClient;
    private readonly ILogger<YtDlpDownloadService> _logger;

    public YtDlpDownloadService(HttpClient httpClient, ILogger<YtDlpDownloadService> logger)
    {
        _httpClient = httpClient;
        _logger = logger;
    }

    public async Task<string> DownloadAndTagTrackAsync(SpotTrackDto track, AudioFormatInfo? format = null, CancellationToken cancellationToken = default, AudioQualityInfo? quality = null)
    {
        var outputFormat = format ?? AudioFormatInfo.Mp3;
        var outputQuality = quality ?? AudioQualityInfo.K320;
        var searchQuery = $"{track.Artist} - {track.Title}";
        _logger.LogInformation("Шукаємо на YouTube через yt-dlp ({Format}): {Query}", outputFormat.Label, searchQuery);

        // Створюємо тимчасову директорію для завантаження
        EnsureSufficientDiskSpace();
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
                var candidateArgs = BuildYtDlpArgs(videoUrl, outputTemplate, outputFormat, outputQuality, cookiesPath: null);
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
                    candidateArgs = BuildYtDlpArgs(videoUrl, outputTemplate, outputFormat, outputQuality, tempCookiesPath);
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

            // Never serve a source/container file under a different requested extension.
            if (!File.Exists(expectedOutput))
            {
                var files = Directory.GetFiles(tempDir);
                _logger.LogWarning("Очікуваний файл формату {Format} не створений. Файли: {Files}",
                    outputFormat.Label, string.Join(", ", files));
                throw new InvalidOperationException($"Не вдалося конвертувати трек у формат {outputFormat.Label}.");
            }

            await EnsureOutputFormatAsync(expectedOutput, outputFormat, cancellationToken);

            if (new FileInfo(expectedOutput).Length > MaxTrackFileBytes)
                throw new InvalidOperationException("Файл треку завеликий для тимчасового сховища сервера (ліміт 100 MiB).");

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
}
