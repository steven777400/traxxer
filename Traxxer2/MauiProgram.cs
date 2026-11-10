using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.DependencyInjection;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Services;

namespace Traxxer2
{
    public static class MauiProgram
    {
        public static MauiApp CreateMauiApp()
        {
            var builder = MauiApp.CreateBuilder();
            builder
                .UseMauiApp<App>()
                .UseSkiaSharp()
                .ConfigureFonts(fonts =>
                {
                    fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                    fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                });

            RegisterServices(builder.Services);

#if DEBUG
            builder.Logging.AddDebug();
#endif

            var app = builder.Build();

            // Singletons are lazy; create the walk saver now so it hears about every walk, even one that ends
            // in the background service before any page has been shown.
            app.Services.GetRequiredService<WalkPersistenceService>();

            // Likewise for the walk namer; it also names walks that were saved while offline.
            _ = app.Services.GetRequiredService<WalkNamingService>().RetryPendingAsync();

            return app;
        }

        static void RegisterServices(IServiceCollection services)
        {
            // Platform-independent logic (tracking, filters, view models).
            services.AddTraxxerCore();

            // MAUI Essentials entry points the adapters depend on.
            services.TryAddSingleton<IGeolocation>(_ => Geolocation.Default);
            services.TryAddSingleton<IDeviceDisplay>(_ => DeviceDisplay.Current);
            services.TryAddSingleton<IGeocoding>(_ => Geocoding.Default);
            services.TryAddSingleton<IConnectivity>(_ => Connectivity.Current);

            // Used to look up named map features near a walk (OpenStreetMap asks clients to identify themselves).
            services.TryAddSingleton(_ =>
            {
                var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd($"Traxxer2/{AppInfo.Current.VersionString}");
                return http;
            });

            // Platform adapters implementing the Core abstractions.
            services.AddSingleton<ILocationService, MauiLocationService>();
            services.AddSingleton<IPermissionService, MauiPermissionService>();
            services.AddSingleton<IScreenWakeService, MauiScreenWakeService>();
#if ANDROID
            services.AddSingleton<IBackgroundTrackingService, AndroidBackgroundTrackingService>();
#else
            services.AddSingleton<IBackgroundTrackingService, NoOpBackgroundTrackingService>();
#endif
            services.AddSingleton<IDialogService, MauiDialogService>();
            services.AddSingleton<INavigationService, ShellNavigationService>();
            services.AddSingleton<IUiTicker, DispatcherUiTicker>();
#if ANDROID
            services.AddSingleton<IUserNotificationService, AndroidUserNotificationService>();
#else
            services.AddSingleton<IUserNotificationService, NoOpUserNotificationService>();
#endif

            // Finished walks are stored as one JSON file each in the app's private data directory.
            services.AddSingleton<IWalkRepository>(_ =>
                new JsonWalkRepository(Path.Combine(FileSystem.AppDataDirectory, "walks")));

            // The page attaches its map control to this instance, so the view model and the page share it.
            services.AddSingleton<MapsuiMapService>();
            services.AddSingleton<IMapService>(sp => sp.GetRequiredService<MapsuiMapService>());
            services.AddSingleton<ICompassService, MauiCompassService>();

            // Saving and sharing saved walks (GPX file, or an image of the map and summary).
            services.AddSingleton<IWalkImageRenderer, WalkImageRenderer>();
            services.AddSingleton<IPhotoLibrary, AndroidPhotoLibrary>();
            services.AddSingleton<IWalkExportService, WalkExportService>();

            services.AddTransient<MainPage>();
            services.AddTransient<CalendarPage>();
            services.AddTransient<ComingSoonPage>();
        }
    }
}
