using System.Threading.RateLimiting;

namespace SpotGet.Infrastructure;

internal static class RateLimitRegistrationExtensions
{
    public static IServiceCollection AddSpotGetRateLimiting(this IServiceCollection services)
    {
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                CreateIpPartition(context, permitLimit: 120));

            options.AddPolicy("download", context => CreateIpPartition(context, permitLimit: 10, policy: "download"));
            options.AddPolicy("info", context => CreateIpPartition(context, permitLimit: 30, policy: "info"));
            options.AddPolicy("polling", context => CreateIpPartition(context, permitLimit: 30, policy: "polling"));
            options.AddPolicy("github", context => CreateIpPartition(context, permitLimit: 30, policy: "github"));
        });

        return services;
    }

    private static RateLimitPartition<string> CreateIpPartition(HttpContext context, int permitLimit, string? policy = null)
    {
        var ip = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var partitionKey = policy is null ? ip : $"{policy}:{ip}";

        return RateLimitPartition.GetFixedWindowLimiter(partitionKey, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permitLimit,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        });
    }
}
