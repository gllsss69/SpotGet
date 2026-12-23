using System.Net;
using Microsoft.AspNetCore.HttpOverrides;
using SpotGet.Endpoints;
using SpotGet.Infrastructure;
using SpotGet.Services;

var builder = WebApplication.CreateBuilder(args);

builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 16 * 1024);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.ForwardLimit = 1;
    var trustedProxies = builder.Configuration["TrustedProxies"];
    if (!string.IsNullOrWhiteSpace(trustedProxies))
    {
        foreach (var value in trustedProxies.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IPAddress.TryParse(value, out var proxy))
                options.KnownProxies.Add(proxy);
            else if (System.Net.IPNetwork.TryParse(value, out var network))
                options.KnownIPNetworks.Add(network);
        }
    }
});

builder.Services.AddSpotGetServices();
builder.Services.AddSpotGetRateLimiting();

// OpenAPI (Swagger)
builder.Services.AddOpenApi();

var app = builder.Build();

// Middleware pipeline
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
    app.UseHsts();
app.UseHttpsRedirection();
app.UseRateLimiter();

// HTTP Security Headers
app.Use(async (context, next) =>
{
    context.Response.Headers.Append("X-Content-Type-Options", "nosniff");
    context.Response.Headers.Append("X-Frame-Options", "DENY");
    context.Response.Headers.Append("Referrer-Policy", "strict-origin-when-cross-origin");
    context.Response.Headers.Append("Permissions-Policy", "camera=(), microphone=(), geolocation=()");
    context.Response.Headers.Append("Content-Security-Policy", "default-src 'self'; base-uri 'self'; form-action 'self'; object-src 'none'; img-src 'self' data: https:; media-src 'self' https:; style-src 'self' 'unsafe-inline'; font-src 'self' data:; connect-src 'self'");
    await next();
});

// Статичні файли з wwwroot (HTML/JS/CSS для фронтенду).
app.UseDefaultFiles();  // index.html як дефолтний документ
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (string.Equals(Path.GetExtension(context.File.Name), ".html", StringComparison.OrdinalIgnoreCase))
            context.Context.Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
    }
});

// Endpoints

app.MapTrackEndpoints();
app.MapCollectionEndpoints();
app.MapSystemEndpoints();

// Обмежуємо /health лише локальними запитами (Docker Healthcheck)
app.UseWhen(
    context => context.Request.Path.Equals("/health", StringComparison.OrdinalIgnoreCase),
    branch => branch.Use(async (context, next) =>
    {
        var remoteIp = context.Connection.RemoteIpAddress;
        if (remoteIp is null || !IPAddress.IsLoopback(remoteIp) || context.Request.Headers.ContainsKey("X-Forwarded-For"))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        await next();
    }));

// Ендпоінт для перевірки стану застосунку та залежностей (Docker Healthcheck)
app.MapHealthChecks("/health");

app.Run();
