using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;
using Traxxer2.Controls;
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

            // Register after Build() so MAUI's own Label remappings (MaxLines, LineBreakMode) are already in place
            // and AutoFitText runs after them.
            AutoFitText.Configure();

            Mapsui.Tiling.OpenStreetMap.DefaultCache = app.Services.GetRequiredService<OsmTileDiskCache>();

            // Singletons are lazy; create the walk saver now so it hears about every walk, even one that ends
            // in the background service before any page has been shown.
            app.Services.GetRequiredService<WalkPersistenceService>();

            // Likewise for the walk namer; it also names walks that were saved while offline. It is created here on the UI
            // thread so it announces renamed walks there, but that startup pass reads every saved walk and looks up
            // places, so it runs on the thread pool instead of holding up the first screen.
            var walkNaming = app.Services.GetRequiredService<WalkNamingService>();
            _ = Task.Run(() => walkNaming.RetryPendingAsync());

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
            services.TryAddSingleton<IAppInfo>(_ => AppInfo.Current);
            services.TryAddSingleton<ILauncher>(_ => Launcher.Default);
            services.TryAddSingleton<IPreferences>(_ => Preferences.Default);

            // OpenStreetMap tiles and naming lookups share a contactable identity. Tiles are retained on disk for at
            // least seven days, and the same cache serves interactive maps and exported walk images. The cache directory
            // is looked up on first use, off the UI thread, because on Android finding it touches the disk.
            services.AddSingleton(sp => new OsmTileDiskCache(
                () => Path.Combine(FileSystem.CacheDirectory, "osm-tiles"),
                sp.GetRequiredService<Microsoft.Extensions.Logging.ILogger<OsmTileDiskCache>>()));
            services.AddSingleton<BruTile.Cache.IPersistentCache<byte[]>>(sp => sp.GetRequiredService<OsmTileDiskCache>());
            services.TryAddSingleton(_ =>
            {
                var http = new HttpClient();
                http.DefaultRequestHeaders.UserAgent.ParseAdd(OsmTilePolicy.UserAgent);
                return http;
            });

            // Platform adapters implementing the Core abstractions.
            services.AddSingleton<ILocationService, MauiLocationService>();
            services.AddSingleton<IPermissionService, MauiPermissionService>();
            services.AddSingleton<IScreenWakeService, MauiScreenWakeService>();

            services.AddSingleton<IBackgroundTrackingService, AndroidBackgroundTrackingService>();

            services.AddSingleton<IDialogService, MauiDialogService>();
            services.AddSingleton<INavigationService, ShellNavigationService>();
            services.AddSingleton<IUiTicker, DispatcherUiTicker>();

            services.AddSingleton<IUserNotificationService, AndroidUserNotificationService>();
            services.AddSingleton<IVibrationService, AndroidVibrationService>();


            // Finished walks are stored as one JSON file each in the app's private data directory. It is looked up on
            // first use, on the thread pool, because on Android finding it touches the disk.
            services.AddSingleton<IWalkRepository>(_ =>
                new JsonWalkRepository(() => Path.Combine(FileSystem.AppDataDirectory, "walks")));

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
            services.AddTransient<AboutPage>();
            services.AddTransient<ComingSoonPage>();
        }
    }
}
