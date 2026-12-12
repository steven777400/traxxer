using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Menu;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;
using Traxxer2.Core.Updates;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the platform-independent services: tracking options, the location filter pipeline,
    /// <see cref="ITrackingService"/>, <see cref="WalkPersistenceService"/> (also exposed as
    /// <see cref="IWalkSavedSource"/>), <see cref="WalkNamingService"/> (also exposed as <see cref="IWalkNamedSource"/>;
    /// it names saved walks after nearby places through <see cref="IWalkNamer"/>), <see cref="IAppUpdateService"/>
    /// (which checks GitHub Releases through <see cref="ILatestReleaseClient"/> and prompts once per release tag),
    /// <see cref="MainViewModel"/> (also exposed as <see cref="IWalkDetailPresenter"/>;
    /// it listens to <see cref="IWalkSavedSource"/> to show each walk once it is saved),
    /// <see cref="HistoryViewModel"/> (the saved-walk list, shown inside the menu drawer) and
    /// <see cref="MenuViewModel"/> (listing <see cref="AppMenuCatalog.Default"/> unless the host registers its own
    /// <c>IReadOnlyList&lt;AppMenuItem&gt;</c> first), <see cref="CalendarPageViewModel"/> (the full-page calendar
    /// opened from the menu) and <see cref="AboutPageViewModel"/> (the About page opened from the menu).
    /// The host must still register the platform services (<c>ILocationService</c>, <c>IPermissionService</c>,
    /// <c>IDialogService</c>, <c>IMapService</c>, <c>IScreenWakeService</c>, <c>IBackgroundTrackingService</c>,
    /// <c>IUiTicker</c>, <c>IUserNotificationService</c>, <c>IVibrationService</c>, <c>INavigationService</c>,
    /// <c>IGeocoding</c>, <c>IConnectivity</c>, <c>IAppInfo</c>, <c>ILauncher</c>, <c>IPreferences</c>, an <c>HttpClient</c> for the map feature lookups) and
    /// <see cref="IWalkRepository"/>.
    /// </summary>
    /// <param name="services">The service collection.</param>
    /// <param name="options">Tracking thresholds; the defaults are used when omitted.</param>
    /// <remarks>
    /// Add more <see cref="ILocationFilter"/> registrations to extend filtering; they run in registration order.
    /// <see cref="WalkPersistenceService"/> only saves walks that finish while it exists, so the host should resolve it
    /// once at startup, and likewise <see cref="WalkNamingService"/>.
    /// </remarks>
    public static IServiceCollection AddTraxxerCore(this IServiceCollection services, TrackingOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddSingleton(options ?? new TrackingOptions());
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILocationFilter, TimestampOrderFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILocationFilter, AccuracyFilter>());
        services.TryAddEnumerable(ServiceDescriptor.Singleton<ILocationFilter, MinMovementFilter>());
        services.TryAddSingleton<LocationFilterPipeline>();

        services.TryAddSingleton<ITrackingService, TrackingService>();

        services.TryAddSingleton(new WalkPersistenceOptions());
        services.TryAddSingleton<WalkPersistenceService>();
        services.TryAddSingleton<IWalkSavedSource>(sp => sp.GetRequiredService<WalkPersistenceService>());
        
        services.TryAddSingleton<GeocodingWalkNamer>();
        services.TryAddSingleton<IWalkNamer, CompositeWalkNamer>();
        services.TryAddSingleton<WalkNamingService>();
        services.TryAddSingleton<IWalkNamedSource>(sp => sp.GetRequiredService<WalkNamingService>());

        services.TryAddSingleton(new AppUpdateOptions());
        services.TryAddSingleton<ILatestReleaseClient, GitHubLatestReleaseClient>();
        services.TryAddSingleton<IAppUpdateService, AppUpdateService>();

        services.TryAddSingleton<MainViewModel>();
        services.TryAddSingleton<IWalkDetailPresenter>(sp => sp.GetRequiredService<MainViewModel>());
        services.TryAddSingleton<HistoryViewModel>();

        services.TryAddSingleton(AppMenuCatalog.Default);
        services.TryAddSingleton<MenuViewModel>();
        services.TryAddSingleton<CalendarPageViewModel>();
        services.TryAddSingleton<AboutPageViewModel>();

        return services;
    }
}
