using SpotGet.Models;
using SpotGet.Services;

namespace SpotGet.Endpoints;

internal static class CollectionEndpoints
{
    public static void MapCollectionEndpoints(this WebApplication app)
    {
        app.MapPost("/api/collection-info", async (TrackRequest request, ISpotifyService spotify, CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url) || request.Url.Length > 2000)
                return Results.BadRequest(new { error = "Посилання не може бути порожнім або занадто довгим." });

            try
            {
                var collection = await spotify.GetCollectionInfoAsync(request.Url, cancellationToken);
                return Results.Ok(collection);
            }
            catch (ArgumentException ex)
            {
                return Results.BadRequest(new { error = ex.Message });
            }
            catch (HttpRequestException ex)
            {
                app.Logger.LogWarning(ex, "Spotify запит колекції завершився помилкою.");
                return Results.Problem(detail: "Не вдалося отримати дані Spotify. Спробуйте пізніше.", statusCode: StatusCodes.Status502BadGateway);
            }
            catch (InvalidOperationException ex)
            {
                app.Logger.LogWarning(ex, "Spotify повернув неочікувані дані колекції.");
                return Results.Problem(detail: "Не вдалося прочитати колекцію Spotify. Спробуйте пізніше.", statusCode: StatusCodes.Status502BadGateway);
            }
        })
        .WithName("GetCollectionInfo")
        .WithDescription("Повертає список треків Spotify-альбому або плейліста.")
        .RequireRateLimiting("info");

        app.MapPost("/api/download-collection", (TrackRequest request, HttpContext context, CollectionDownloadJobService jobs) =>
        {
            if (string.IsNullOrWhiteSpace(request.Url) || request.Url.Length > 2000)
                return Results.BadRequest(new { error = "Посилання не може бути порожнім або занадто довгим." });

            if (!AudioFormatInfo.TryParse(request.Format, out var outputFormat))
                return Results.BadRequest(new { error = "Непідтримуваний аудіоформат. Дозволені: mp3, flac, wav." });

            if (!AudioQualityInfo.TryParse(request.Quality, out var outputQuality))
                return Results.BadRequest(new { error = "Непідтримувана якість MP3. Дозволені: 128, 192 або 320 kbps." });

            if (!context.Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase))
                return Results.Conflict(new { error = "Оновіть сторінку перед початком завантаження." });

            try
            {
                var clientKey = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var jobId = jobs.Enqueue(request.Url, clientKey, outputFormat, outputQuality);
                return Results.Accepted($"/api/download-collection/{jobId}", new { jobId });
            }
            catch (InvalidOperationException ex)
            {
                return Results.Problem(detail: ex.Message, statusCode: StatusCodes.Status503ServiceUnavailable);
            }
        })
        .WithName("DownloadCollection")
        .WithDescription("Завантажує треки альбому або плейліста в ZIP-архів.")
        .RequireRateLimiting("download");

        app.MapGet("/api/download-collection/{jobId:guid}", (Guid jobId, HttpContext context, CollectionDownloadJobService jobs) =>
        {
            var status = jobs.GetStatus(jobId);
            if (status is null) return Results.NotFound();
            context.Response.Headers.CacheControl = "no-store";
            return Results.Ok(status);
        })
        .RequireRateLimiting("polling");

        app.MapGet("/api/download-collection/{jobId:guid}/file", (Guid jobId, HttpContext context, CollectionDownloadJobService jobs) =>
        {
            var artifact = jobs.GetArtifact(jobId);
            if (artifact is null)
            {
                var status = jobs.GetStatus(jobId);
                if (status is null) return Results.NotFound();
                if (status.Status == "failed")
                    return Results.Problem(detail: status.Error ?? "Не вдалося зібрати ZIP-архів.", statusCode: StatusCodes.Status500InternalServerError);
                return Results.Conflict(new { error = "Архів ще готується." });
            }

            context.Response.Headers["X-SpotGet-Skipped-Tracks"] = artifact.Skipped.ToString();
            if (!jobs.TryBeginFileTransfer(jobId))
                return Results.Conflict(new { error = "Архів уже передається або його вже завантажили." });

            context.Response.OnCompleted(() =>
            {
                jobs.MarkFileDelivered(jobId, artifact.Directory);
                return Task.CompletedTask;
            });
            return Results.File(artifact.Path, "application/zip", artifact.FileName);
        })
        .RequireRateLimiting("polling");
    }
}
