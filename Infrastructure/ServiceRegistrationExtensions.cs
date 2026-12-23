using SpotGet.Services;

namespace SpotGet.Infrastructure;

internal static class ServiceRegistrationExtensions
{
    public static IServiceCollection AddSpotGetServices(this IServiceCollection services)
    {
        // Кешування метаданих Spotify в пам'яті
        services.AddMemoryCache();

        // HTTP-клієнти для SpotifyService та DownloadService
        services.AddHttpClient<ISpotifyService, SpotifyService>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient<IDownloadService, YtDlpDownloadService>()
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient("SpotifyImages")
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddHttpClient("GitHubApi", client =>
            {
                client.Timeout = TimeSpan.FromSeconds(5);
            })
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
        services.AddSingleton<GitHubStarsService>();

        // Черга завантажень (макс. 3 одночасних завантаження з YouTube)
        services.AddSingleton(new DownloadQueue(maxConcurrent: 3));
        services.AddSingleton<CollectionDownloadJobService>();
        services.AddHostedService(provider => provider.GetRequiredService<CollectionDownloadJobService>());

        // Фоновий сервіс для очищення тимчасових файлів spotget_*
        services.AddHostedService<TempFileCleanupService>();

        // Перевірка здоров'я системи (yt-dlp, ffmpeg, дисковий простір)
        services.AddHealthChecks()
            .AddCheck<SystemHealthCheck>("system_health");
        return services;
    }
}
