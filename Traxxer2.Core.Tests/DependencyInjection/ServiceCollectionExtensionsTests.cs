using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NSubstitute;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.DependencyInjection;
using Traxxer2.Core.Menu;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tests.Fakes;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Tracking.Filters;
using Traxxer2.Core.Updates;
using Traxxer2.Core.ViewModels;

namespace Traxxer2.Core.Tests.DependencyInjection;

[TestClass]
public class ServiceCollectionExtensionsTests
{
    /// <summary>Stands in for the platform adapters the host application registers.</summary>
    static ServiceCollection CreateServicesWithPlatformFakes()
    {
        var services = new ServiceCollection();
        services.AddSingleton<ILocationService>(new FakeLocationService());
        services.AddSingleton(Substitute.For<IPermissionService>());
        services.AddSingleton(Substitute.For<IDialogService>());
        services.AddSingleton(Substitute.For<IMapService>());
        services.AddSingleton(Substitute.For<IScreenWakeService>());
        services.AddSingleton(Substitute.For<IBackgroundTrackingService>());
        services.AddSingleton<IUiTicker>(new FakeUiTicker());
        services.AddSingleton(Substitute.For<IUserNotificationService>());
        services.AddSingleton(Substitute.For<IVibrationService>());
        services.AddSingleton(Substitute.For<INavigationService>());
        services.AddSingleton(Substitute.For<IWalkRepository>());
        services.AddSingleton(Substitute.For<Microsoft.Maui.Devices.Sensors.IGeocoding>());
        services.AddSingleton(Substitute.For<Microsoft.Maui.Networking.IConnectivity>());
        services.AddSingleton(Substitute.For<Microsoft.Maui.ApplicationModel.IAppInfo>());
        services.AddSingleton(Substitute.For<Microsoft.Maui.ApplicationModel.ILauncher>());
        services.AddSingleton(Substitute.For<Microsoft.Maui.Storage.IPreferences>());
        services.AddSingleton(new HttpClient());
        return services;
    }

    static ServiceProvider BuildProvider(ServiceCollection services) =>
        services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

    [TestMethod]
    public void AddTraxxerCore_WithPlatformServices_ResolvesTheViewModel()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.IsNotNull(provider.GetRequiredService<MainViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTrackingServiceAsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var tracking = provider.GetRequiredService<ITrackingService>();
        Assert.IsInstanceOfType<TrackingService>(tracking);
        Assert.AreSame(tracking, provider.GetRequiredService<ITrackingService>());
    }

    [TestMethod]
    public void AddTraxxerCore_ViewModelIsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(provider.GetRequiredService<MainViewModel>(), provider.GetRequiredService<MainViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_WalkDetailPresenterIsTheMainViewModel()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(provider.GetRequiredService<MainViewModel>(), provider.GetRequiredService<IWalkDetailPresenter>());
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheHistoryViewModelWithThePresenter()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.IsNotNull(provider.GetRequiredService<HistoryViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_HostPresenterWinsOverTheDefault()
    {
        var services = CreateServicesWithPlatformFakes();
        var presenter = Substitute.For<IWalkDetailPresenter>();
        services.AddSingleton(presenter);
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(presenter, provider.GetRequiredService<IWalkDetailPresenter>());
    }

    [TestMethod]
    public void AddTraxxerCore_RegistersTheStandardFiltersInOrder()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var filters = provider.GetServices<ILocationFilter>().ToArray();
        Assert.HasCount(3, filters);
        Assert.IsInstanceOfType<TimestampOrderFilter>(filters[0]);
        Assert.IsInstanceOfType<AccuracyFilter>(filters[1]);
        Assert.IsInstanceOfType<MinMovementFilter>(filters[2]);
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutOptions_UsesDefaultTrackingOptions()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var options = provider.GetRequiredService<TrackingOptions>();
        Assert.AreEqual(new TrackingOptions(), options);
    }

    [TestMethod]
    public void AddTraxxerCore_WithOptions_UsesTheSuppliedInstance()
    {
        var services = CreateServicesWithPlatformFakes();
        var custom = new TrackingOptions { MaxAccuracyMeters = 10, MinMovementMeters = 1 };
        services.AddTraxxerCore(custom);

        using var provider = BuildProvider(services);

        Assert.AreSame(custom, provider.GetRequiredService<TrackingOptions>());
    }

    [TestMethod]
    public void AddTraxxerCore_UsesTheSystemClockByDefault()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(TimeProvider.System, provider.GetRequiredService<TimeProvider>());
    }

    [TestMethod]
    public void AddTraxxerCore_DoesNotOverrideAnExistingTimeProvider()
    {
        var services = CreateServicesWithPlatformFakes();
        var fake = new Microsoft.Extensions.Time.Testing.FakeTimeProvider();
        services.AddSingleton<TimeProvider>(fake);
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(fake, provider.GetRequiredService<TimeProvider>());
    }

    [TestMethod]
    public void AddTraxxerCore_CalledTwice_DoesNotDuplicateFilters()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.HasCount(3, provider.GetServices<ILocationFilter>());
    }

    [TestMethod]
    public void AddTraxxerCore_AdditionalFilters_RunAfterTheStandardOnes()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();
        services.AddSingleton<ILocationFilter>(Substitute.For<ILocationFilter>());

        using var provider = BuildProvider(services);

        var filters = provider.GetServices<ILocationFilter>().ToArray();
        Assert.HasCount(4, filters);
        Assert.IsInstanceOfType<TimestampOrderFilter>(filters[0]);
        Assert.IsInstanceOfType<AccuracyFilter>(filters[1]);
        Assert.IsInstanceOfType<MinMovementFilter>(filters[2]);
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheWalkPersistenceServiceAsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var persistence = provider.GetRequiredService<WalkPersistenceService>();
        Assert.AreSame(persistence, provider.GetRequiredService<WalkPersistenceService>());
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutPersistenceOptions_UsesDefaults()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreEqual(new WalkPersistenceOptions(), provider.GetRequiredService<WalkPersistenceOptions>());
    }

    [TestMethod]
    public void AddTraxxerCore_DoesNotOverrideExistingPersistenceOptions()
    {
        var services = CreateServicesWithPlatformFakes();
        var custom = new WalkPersistenceOptions { MinDistanceMeters = 50 };
        services.AddSingleton(custom);
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(custom, provider.GetRequiredService<WalkPersistenceOptions>());
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheHistoryViewModelAsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var history = provider.GetRequiredService<HistoryViewModel>();
        Assert.AreSame(history, provider.GetRequiredService<HistoryViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_WalkSavedSourceIsTheWalkPersistenceService()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(
            provider.GetRequiredService<WalkPersistenceService>(),
            provider.GetRequiredService<IWalkSavedSource>());
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutAWalkRepository_FailsValidationOnBuild()
    {
        var services = CreateServicesWithPlatformFakes();
        services.RemoveAll<IWalkRepository>();
        services.AddTraxxerCore();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutANotificationService_FailsValidationOnBuild()
    {
        var services = CreateServicesWithPlatformFakes();
        services.RemoveAll<IUserNotificationService>();
        services.AddTraxxerCore();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheMenuViewModelAsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var menu = provider.GetRequiredService<MenuViewModel>();
        Assert.AreSame(menu, provider.GetRequiredService<MenuViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheCalendarPageViewModelAsASingletonSharingTheHistory()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var page = provider.GetRequiredService<CalendarPageViewModel>();
        Assert.AreSame(page, provider.GetRequiredService<CalendarPageViewModel>());
        Assert.AreSame(provider.GetRequiredService<HistoryViewModel>(), page.History);
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheAboutPageViewModelAsASingleton()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var page = provider.GetRequiredService<AboutPageViewModel>();
        Assert.AreSame(page, provider.GetRequiredService<AboutPageViewModel>());
    }

    [TestMethod]
    public void AddTraxxerCore_ResolvesTheAppUpdateServiceAndClientAsSingletons()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        var updates = provider.GetRequiredService<IAppUpdateService>();
        Assert.IsInstanceOfType<AppUpdateService>(updates);
        Assert.AreSame(updates, provider.GetRequiredService<IAppUpdateService>());

        var client = provider.GetRequiredService<ILatestReleaseClient>();
        Assert.IsInstanceOfType<GitHubLatestReleaseClient>(client);
        Assert.AreSame(client, provider.GetRequiredService<ILatestReleaseClient>());
    }

    [TestMethod]
    public void AddTraxxerCore_DoesNotOverrideExistingAppUpdateOptions()
    {
        var services = CreateServicesWithPlatformFakes();
        var custom = new AppUpdateOptions { CheckInterval = TimeSpan.FromHours(6) };
        services.AddSingleton(custom);
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(custom, provider.GetRequiredService<AppUpdateOptions>());
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutPreferences_FailsValidationOnBuild()
    {
        var services = CreateServicesWithPlatformFakes();
        services.RemoveAll<Microsoft.Maui.Storage.IPreferences>();
        services.AddTraxxerCore();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }

    [TestMethod]
    public void AddTraxxerCore_MenuHostsTheSharedHistoryViewModel()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(provider.GetRequiredService<HistoryViewModel>(), provider.GetRequiredService<MenuViewModel>().History);
    }

    [TestMethod]
    public void AddTraxxerCore_MenuListsTheDefaultCatalog()
    {
        var services = CreateServicesWithPlatformFakes();
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(AppMenuCatalog.Default, provider.GetRequiredService<MenuViewModel>().Items);
    }

    [TestMethod]
    public void AddTraxxerCore_DoesNotOverrideExistingMenuItems()
    {
        var services = CreateServicesWithPlatformFakes();
        IReadOnlyList<AppMenuItem> custom = [new AppMenuItem("custom", "Custom", "custom", "custom-route")];
        services.AddSingleton(custom);
        services.AddTraxxerCore();

        using var provider = BuildProvider(services);

        Assert.AreSame(custom, provider.GetRequiredService<MenuViewModel>().Items);
    }

    [TestMethod]
    public void AddTraxxerCore_WithoutANavigationService_FailsValidationOnBuild()
    {
        var services = CreateServicesWithPlatformFakes();
        services.RemoveAll<INavigationService>();
        services.AddTraxxerCore();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }

    [TestMethod]
    public void AddTraxxerCore_NullServices_Throws() =>
        Assert.Throws<ArgumentNullException>(() => ServiceCollectionExtensions.AddTraxxerCore(null!));

    [TestMethod]
    public void AddTraxxerCore_WithoutPlatformServices_FailsValidationOnBuild()
    {
        var services = new ServiceCollection();
        services.AddTraxxerCore();

        Assert.Throws<AggregateException>(() => BuildProvider(services));
    }
}
