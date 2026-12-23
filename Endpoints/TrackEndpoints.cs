using System.Net;
using SpotGet.Models;
using SpotGet.Services;

namespace SpotGet.Endpoints;

internal static class TrackEndpoints
{
    public static void MapTrackEndpoints(this WebApplication app)
    {
        app.MapPost("/api/track-info", async (TrackRequest request, ISpotifyService spotify, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url) || request.Url.Length > 2000)
                return Results.BadRequest(new { error = "Поле 'url' не може бути порожнім або занадто довгим." });

            try
            {
                var track = await spotify.GetTrackInfoAsync(request.Url, cancellationToken);
                return Results.Ok(track);
            }
            catch (ArgumentException ex)
            {
                // Невалідне посилання.
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (HttpRequestException ex)
            {
                app.Logger.LogWarning(ex, "Spotify запит метаданих треку завершився помилкою.");
                return Results.Problem(
                    detail: "Не вдалося отримати дані Spotify. Спробуйте пізніше.",
                    statusCode: StatusCodes.Status502BadGateway);
            }
        })
        .WithName("GetTrackInfo")
        .WithDescription("Повертає метадані Spotify-треку за посиланням.")
        .RequireRateLimiting("info");

        app.MapPost("/api/download", async (TrackRequest request, HttpContext context, ISpotifyService spotify, IDownloadService downloader, DownloadQueue queue) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url) || request.Url.Length > 2000)
                return Results.BadRequest(new { error = "Поле 'url' не може бути порожнім або занадто довгим." });

            if (!AudioFormatInfo.TryParse(request.Format, out var outputFormat))
                return Results.BadRequest(new { error = "Непідтримуваний аудіоформат. Дозволені: mp3, flac, wav." });

            if (!AudioQualityInfo.TryParse(request.Quality, out var outputQuality))
                return Results.BadRequest(new { error = "Непідтримувана якість MP3. Дозволені: 128, 192 або 320 kbps." });

            try
            {
                var track = await spotify.GetTrackInfoAsync(request.Url, context.RequestAborted);
                var filePath = await queue.EnqueueAsync(ct => downloader.DownloadAndTagTrackAsync(track, outputFormat, ct, outputQuality), context.RequestAborted);
                var fileName = $"{SafeDownloadFilePart($"{track.Artist} - {track.Title}")}.{outputFormat.Extension}";

                var stream = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, FileOptions.DeleteOnClose);
                return Results.File(stream, outputFormat.ContentType, fileName);
            }
            catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
            {
                return Results.Empty;
            }
            catch (Exception ex)
            {
                app.Logger.LogError(ex, "Не вдалося завантажити трек.");
                return Results.Problem(detail: "Не вдалося завантажити трек. Спробуйте пізніше.", statusCode: StatusCodes.Status500InternalServerError);
            }
        })
        .WithName("DownloadTrack")
        .WithDescription("Завантажує аудіо треку (MP3, FLAC або WAV) за Spotify посиланням.")
        .RequireRateLimiting("download");

        app.MapPost("/api/download-cover", async (CoverDownloadRequest request, IHttpClientFactory httpClientFactory) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url) || request.Url.Length > 2000 ||
                string.IsNullOrWhiteSpace(request.FileName) || request.FileName.Length > 200)
                return Results.BadRequest(new { error = "Некоректне посилання або назва обкладинки." });

            if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var imageUri) || !IsSpotifyImageUri(imageUri))
                return Results.BadRequest(new { error = "Дозволено завантажувати лише зображення з CDN Spotify." });

            const long maxImageBytes = 15 * 1024 * 1024;
            using var client = httpClientFactory.CreateClient("SpotifyImages");
            HttpResponseMessage? imageResponse = null;

            try
            {
                for (var redirect = 0; redirect <= 3; redirect++)
                {
                    var response = await client.GetAsync(imageUri, HttpCompletionOption.ResponseHeadersRead);
                    if (response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or
                        HttpStatusCode.SeeOther or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
                    {
                        var location = response.Headers.Location;
                        response.Dispose();
                        if (location is null || redirect == 3)
                            return Results.Problem("Spotify CDN повернув забагато перенаправлень.", statusCode: StatusCodes.Status502BadGateway);

                        var nextUri = location.IsAbsoluteUri ? location : new Uri(imageUri, location);
                        if (!IsSpotifyImageUri(nextUri))
                            return Results.BadRequest(new { error = "Перенаправлення веде за межі CDN Spotify." });
                        imageUri = nextUri;
                        continue;
                    }

                    imageResponse = response;
                    break;
                }

                if (imageResponse is null || !imageResponse.IsSuccessStatusCode)
                {
                    var status = imageResponse?.StatusCode ?? HttpStatusCode.BadGateway;
                    imageResponse?.Dispose();
                    return Results.Problem("Не вдалося отримати обкладинку зі Spotify CDN.", statusCode: StatusCodes.Status502BadGateway,
                        extensions: new Dictionary<string, object?> { ["upstreamStatus"] = (int)status });
                }

                using (imageResponse)
                {
                    var contentType = imageResponse.Content.Headers.ContentType?.MediaType?.ToLowerInvariant();
                    var extension = contentType switch
                    {
                        "image/jpeg" => ".jpg",
                        "image/png" => ".png",
                        "image/webp" => ".webp",
                        "image/avif" => ".avif",
                        _ => null
                    };
                    if (extension is null)
                        return Results.Problem("Spotify CDN повернув непідтримуваний формат обкладинки.", statusCode: StatusCodes.Status502BadGateway);

                    if (imageResponse.Content.Headers.ContentLength is > maxImageBytes)
                        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);

                    await using var source = await imageResponse.Content.ReadAsStreamAsync();
                    using var buffer = new MemoryStream();
                    var chunk = new byte[81920];
                    int read;
                    while ((read = await source.ReadAsync(chunk)) > 0)
                    {
                        if (buffer.Length + read > maxImageBytes)
                            return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
                        await buffer.WriteAsync(chunk.AsMemory(0, read));
                    }

                    var baseName = SafeDownloadFilePart(request.FileName);
                    return Results.File(buffer.ToArray(), contentType, $"{baseName}{extension}");
                }
            }
            catch (HttpRequestException)
            {
                imageResponse?.Dispose();
                return Results.Problem("Не вдалося отримати обкладинку зі Spotify CDN.", statusCode: StatusCodes.Status502BadGateway);
            }
        })
        .WithName("DownloadCover")
        .WithDescription("Завантажує обкладинку Spotify з читабельною назвою файла.")
        .RequireRateLimiting("info");
    }

    static bool IsSpotifyImageUri(Uri uri)
    {
        var host = uri.Host;
        var isSpotifyCdn = host.Equals("i.scdn.co", StringComparison.OrdinalIgnoreCase) ||
                           host.EndsWith(".scdn.co", StringComparison.OrdinalIgnoreCase) ||
                           host.Equals("spotifycdn.com", StringComparison.OrdinalIgnoreCase) ||
                           host.EndsWith(".spotifycdn.com", StringComparison.OrdinalIgnoreCase);
        return uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && string.IsNullOrEmpty(uri.UserInfo) && isSpotifyCdn;
    }

    static string SafeDownloadFilePart(string value)
    {
        var safe = new string(value
            .Select(ch => char.IsControl(ch) || "<>:\"/\\|?*".Contains(ch) ? '_' : ch)
            .ToArray())
            .Trim()
            .TrimEnd('.');
        return string.IsNullOrWhiteSpace(safe) ? "Spotify cover" : safe[..Math.Min(safe.Length, 120)];
    }
}
