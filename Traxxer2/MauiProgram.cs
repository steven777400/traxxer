using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using SkiaSharp.Views.Maui.Controls.Hosting;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.DependencyInjection;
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

            return builder.Build();
        }

        static void RegisterServices(IServiceCollection services)
        {
            // Platform-independent logic (tracking, filters, view models).
            services.AddTraxxerCore();

            // MAUI Essentials entry points the adapters depend on.
            services.TryAddSingleton<IGeolocation>(_ => Geolocation.Default);
            services.TryAddSingleton<IDeviceDisplay>(_ => DeviceDisplay.Current);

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
            services.AddSingleton<IUiTicker, DispatcherUiTicker>();

            // The page attaches its map control to this instance, so the view model and the page share it.
            services.AddSingleton<MapsuiMapService>();
            services.AddSingleton<IMapService>(sp => sp.GetRequiredService<MapsuiMapService>());

            services.AddTransient<MainPage>();
        }
    }
}
