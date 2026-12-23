using SpotGet.Services;

namespace SpotGet.Endpoints;

internal static class SystemEndpoints
{
    public static void MapSystemEndpoints(this WebApplication app)
    {
        app.MapGet("/api/github-stars", async (HttpContext context, GitHubStarsService githubStars, CancellationToken cancellationToken) =>
        {
            var stars = await githubStars.GetStarCountAsync(cancellationToken);
            if (stars is null)
                return Results.Problem(detail: "GitHub API тимчасово недоступний.", statusCode: StatusCodes.Status503ServiceUnavailable);

            context.Response.Headers.CacheControl = "public, max-age=300";
            return Results.Ok(new { stars });
        })
        .WithName("GetGitHubStars")
        .WithDescription("Повертає кешовану кількість зірок GitHub-репозиторію SpotGet.")
        .RequireRateLimiting("github");
    }
}
