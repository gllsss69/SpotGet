using System.Text.Json;
using Microsoft.Extensions.Caching.Memory;

namespace SpotGet.Services;

/// <summary>
/// Отримує та кешує кількість зірок GitHub-репозиторію SpotGet.
/// </summary>
public sealed class GitHubStarsService
{
    private const string RepoApiUrl = "https://api.github.com/repos/gllsss69/SpotGet";
    private const string CacheKey = "github:spotget:stars";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan FailureBackoff = TimeSpan.FromMinutes(2);

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IMemoryCache _cache;
    private readonly ILogger<GitHubStarsService> _logger;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private int? _lastKnownStars;
    private DateTimeOffset _retryAfterUtc = DateTimeOffset.MinValue;

    public GitHubStarsService(
        IHttpClientFactory httpClientFactory,
        IMemoryCache cache,
        ILogger<GitHubStarsService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _cache = cache;
        _logger = logger;
    }

    public async Task<int?> GetStarCountAsync(CancellationToken cancellationToken = default)
    {
        if (_cache.TryGetValue(CacheKey, out int cachedStars))
            return cachedStars;

        if (DateTimeOffset.UtcNow < _retryAfterUtc)
            return _lastKnownStars;

        await _refreshLock.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(CacheKey, out cachedStars))
                return cachedStars;

            if (DateTimeOffset.UtcNow < _retryAfterUtc)
                return _lastKnownStars;

            using var client = _httpClientFactory.CreateClient("GitHubApi");
            using var request = new HttpRequestMessage(HttpMethod.Get, RepoApiUrl);
            request.Headers.UserAgent.ParseAdd("SpotGet");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("GitHub API повернув {StatusCode} при отриманні кількості зірок.", response.StatusCode);
                _retryAfterUtc = DateTimeOffset.UtcNow.Add(FailureBackoff);
                return _lastKnownStars;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);

            if (!document.RootElement.TryGetProperty("stargazers_count", out var countElement) ||
                !countElement.TryGetInt32(out var stars) || stars < 0)
            {
                _logger.LogWarning("GitHub API не повернув валідне поле stargazers_count.");
                _retryAfterUtc = DateTimeOffset.UtcNow.Add(FailureBackoff);
                return _lastKnownStars;
            }

            _lastKnownStars = stars;
            _retryAfterUtc = DateTimeOffset.MinValue;
            _cache.Set(CacheKey, stars, CacheDuration);
            return stars;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Не вдалося отримати кількість зірок із GitHub API.");
            _retryAfterUtc = DateTimeOffset.UtcNow.Add(FailureBackoff);
            return _lastKnownStars;
        }
        finally
        {
            _refreshLock.Release();
        }
    }
}
