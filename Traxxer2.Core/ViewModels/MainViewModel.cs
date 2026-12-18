using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Mapping;
using Traxxer2.Core.Messaging;
using Traxxer2.Core.Naming;
using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;
using Traxxer2.Core.Updates;

namespace Traxxer2.Core.ViewModels;

/// <summary>
/// View model for the tracking page. Knows nothing about MAUI controls or Mapsui: it drives the map through
/// <see cref="IMapService"/>, shows alerts through <see cref="IDialogService"/> and reads walk state from
/// <see cref="ITrackingService"/>. It also shows a saved walk in place of the live panel (see
/// <see cref="IWalkDetailPresenter"/>), and does so automatically for a walk that has just been saved (see
/// <see cref="IWalkSavedSource"/>). Must be used from the UI thread.
/// </summary>
public sealed partial class MainViewModel : ObservableObject, IWalkDetailPresenter, IDisposable
{
    const DistanceUnit DisplayUnit = TrackingStatusFormatter.DisplayUnit;
    static readonly TimeSpan StatsRefreshInterval = TimeSpan.FromSeconds(1);
    static readonly TimeSpan AutoStopVibrationDuration = TimeSpan.FromMilliseconds(500);
    const int AutoStopNotificationId = 1002;
    const double MinRotationDegrees = 1;
    const string NoReturnText = "--";

    readonly ITrackingService _tracking;
    readonly IPermissionService _permissions;
    readonly IDialogService _dialogs;
    readonly IMapService _map;
    readonly IUiTicker _ticker;
    readonly IWalkSavedSource _walkSaved;
    readonly IWalkNamedSource? _walkNamed;
    readonly ICompassService? _compass;
    readonly IWalkExportService? _export;
    readonly IWalkRepository? _repository;
    readonly IUserNotificationService? _notifications;
    readonly IVibrationService? _vibration;
    readonly IAppUpdateService? _updates;
    bool _isCompassRunning;
    bool _isDeletingWalk;
    bool _updateCheckStarted;
    WalkSummary? _shownWalk;

    // The saved walk being resumed while its location is confirmed: it takes the page over like any walk starting,
    // but its track stays on the map instead of being replaced by the previous session's.
    WalkSummary? _resumingWalk;
    readonly TrackBearingEstimator _bearing = new();

    // The U-turns of the walk under way depend only on its track and stops, which change only when the session's
    // version does, so they are not worked out again for every redraw.
    IReadOnlyList<Location> _liveUTurns = [];
    TrackingSession? _liveUTurnsSession;
    int _liveUTurnsVersion;

    // The way back to the start, like the U-turns, depends only on the track, so it is not worked out again until the
    // session's version changes. The time estimate does depend on the clock, so it is refreshed separately.
    ReturnRoute _returnRoute = ReturnRoute.Empty;
    TrackingSession? _returnRouteSession;
    int _returnRouteVersion;

    Location? _currentLocation;
    bool _isInitializing;
    bool _isPageVisible;
    bool _notificationWarningShown;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    [NotifyCanExecuteChangedFor(nameof(StartStopCommand))]
    [NotifyCanExecuteChangedFor(nameof(RecenterCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeWalkCommand))]
    bool _isInitialized;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StartStopText))]
    [NotifyPropertyChangedFor(nameof(IsTracking))]
    [NotifyPropertyChangedFor(nameof(CanShowWalk))]
    [NotifyPropertyChangedFor(nameof(CanZoomToWalk))]
    [NotifyPropertyChangedFor(nameof(IsStatsVisible))]
    [NotifyPropertyChangedFor(nameof(IsCompassOverlayVisible))]
    [NotifyPropertyChangedFor(nameof(IsCompassElevationVisible))]
    [NotifyPropertyChangedFor(nameof(IsElevationCurrentLabelVisible))]
    [NotifyPropertyChangedFor(nameof(IsReturnInfoVisible))]
    [NotifyPropertyChangedFor(nameof(IsScaleBarVisible))]
    [NotifyCanExecuteChangedFor(nameof(ToggleOrientationCommand))]
    [NotifyCanExecuteChangedFor(nameof(ToggleReturnToStartCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeWalkCommand))]
    TrackingState _state;

    /// <summary>
    /// True when the map is shown track-up: rotated so the GPS direction of travel points up, inside the compass ring.
    /// Only ever set while tracking; every walk starts north-up.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCompassOverlayVisible))]
    [NotifyPropertyChangedFor(nameof(IsCompassElevationVisible))]
    [NotifyPropertyChangedFor(nameof(IsElevationCurrentLabelVisible))]
    bool _isTrackUp;

    /// <summary>The direction of travel from GPS, degrees clockwise from north; 0 until one is known.</summary>
    [ObservableProperty]
    double _trackBearing;

    [ObservableProperty]
    string _elapsedText = DurationFormatter.Format(TimeSpan.Zero);

    [ObservableProperty]
    string _distanceText = DistanceFormatter.Format(0, DisplayUnit);

    /// <summary>The current speed, or <see cref="SpeedFormatter.NoSpeedText"/> when it is unknown or no walk is active.</summary>
    [ObservableProperty]
    string _speedText = SpeedFormatter.NoSpeedText;

    /// <summary>The current speed as a whole number without its unit, e.g. "3"; empty when it is unknown or rounds to zero.</summary>
    [ObservableProperty]
    string _wholeSpeedText = string.Empty;

    /// <summary>The elevation of the walk in progress against distance walked; empty until there are enough altitude readings.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasElevationData))]
    [NotifyPropertyChangedFor(nameof(ElevationTrend))]
    [NotifyPropertyChangedFor(nameof(IsCompassElevationVisible))]
    ElevationProfile _elevation = ElevationProfile.Empty;

    /// <summary>The lowest elevation so far, e.g. "305 ft", or <see cref="ElevationFormatter.NoElevationText"/> when unknown.</summary>
    [ObservableProperty]
    string _minElevationText = ElevationFormatter.NoElevationText;

    /// <summary>The highest elevation so far, e.g. "412 ft", or <see cref="ElevationFormatter.NoElevationText"/> when unknown.</summary>
    [ObservableProperty]
    string _maxElevationText = ElevationFormatter.NoElevationText;

    /// <summary>
    /// The elevation at the latest point of the walk, e.g. "380 ft", or <see cref="ElevationFormatter.NoElevationText"/>
    /// when unknown. It is the smoothed value the graph ends on, so it always lies between the minimum and maximum.
    /// </summary>
    [ObservableProperty]
    string _currentElevationText = ElevationFormatter.NoElevationText;

    /// <summary>
    /// True while the map follows the user's location. Only ever set while tracking; cleared when the user pans
    /// the map, taps the location button again, or tracking ends.
    /// </summary>
    [ObservableProperty]
    bool _isLocationLocked;

    /// <summary>
    /// True while the way back to the start is shown on the map and in the stats. Only ever set while tracking; stays on
    /// until the user turns it off or tracking ends.
    /// </summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsReturnInfoVisible))]
    bool _isReturnToStartOn;

    partial void OnIsReturnToStartOnChanged(bool value) => _tracking.IsReturnToStartActive = value;

    /// <summary>The length of the way back to the start along the walked track, e.g. "0.4 mi", or "--" when there is none yet.</summary>
    [ObservableProperty]
    string _returnDistanceText = NoReturnText;

    /// <summary>The estimated time to walk back to the start, e.g. "17 min", or "--" when there is no route yet.</summary>
    [ObservableProperty]
    string _returnTimeText = NoReturnText;

    string _returnArrivalText = NoReturnText;

    /// <summary>The estimated clock time of arrival back at the start, e.g. "9:42 AM", or "--" when there is no route yet.</summary>
    public string ReturnArrivalText
    {
        get => _returnArrivalText;
        private set => SetProperty(ref _returnArrivalText, value);
    }

    /// <summary>The saved walk being shown instead of the live panel, or null when the live panel is showing.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsViewingWalk))]
    [NotifyPropertyChangedFor(nameof(IsLivePanelVisible))]
    [NotifyPropertyChangedFor(nameof(CanZoomToWalk))]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    [NotifyPropertyChangedFor(nameof(IsScaleBarVisible))]
    [NotifyCanExecuteChangedFor(nameof(SaveImageCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    [NotifyCanExecuteChangedFor(nameof(ResumeWalkCommand))]
    WalkDetailSummary? _walkDetail;

    /// <summary>True while the walk on show is being saved or shared; the export buttons are disabled meanwhile.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanExport))]
    [NotifyCanExecuteChangedFor(nameof(SaveImageCommand))]
    [NotifyCanExecuteChangedFor(nameof(ShareCommand))]
    bool _isExporting;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWalkTitleVisible))]
    bool _isEditingWalkName;

    [ObservableProperty]
    string _walkNameDraft = string.Empty;

    bool _isAutoStopOnReturnEnabled = true;
    MapPointDetail? _selectedMapPoint;
    MapScaleBar _scaleBar = MapScaleBar.Empty;

    bool _isSavingWalkName;

    /// <summary>
    /// True while returning to the walk's start point will stop tracking automatically for the current walk.
    /// Resets to on whenever a walk starts or is resumed.
    /// </summary>
    public bool IsAutoStopOnReturnEnabled
    {
        get => _isAutoStopOnReturnEnabled;
        set
        {
            if (SetProperty(ref _isAutoStopOnReturnEnabled, value))
                _tracking.AutoStopOnReturn = value;
        }
    }

    public MapPointDetail? SelectedMapPoint
    {
        get => _selectedMapPoint;
        set
        {
            if (SetProperty(ref _selectedMapPoint, value))
                OnPropertyChanged(nameof(IsMapPointVisible));
        }
    }

    /// <summary>The distance scale bar for the current map projection and zoom level; empty when the map scale is unknown.</summary>
    public MapScaleBar ScaleBar
    {
        get => _scaleBar;
        private set
        {
            if (SetProperty(ref _scaleBar, value))
                OnPropertyChanged(nameof(IsScaleBarVisible));
        }
    }

    public bool IsWalkTitleVisible => !IsEditingWalkName;

    public bool IsMapPointVisible => SelectedMapPoint is not null;

    public MainViewModel(
        ITrackingService tracking,
        IPermissionService permissions,
        IDialogService dialogs,
        IMapService map,
        IUiTicker ticker,
        IWalkSavedSource walkSaved,
        IWalkNamedSource? walkNamed = null,
        ICompassService? compass = null,
        IWalkExportService? export = null,
        IWalkRepository? repository = null,
        IUserNotificationService? notifications = null,
        IVibrationService? vibration = null,
        IAppUpdateService? updates = null)
    {
        _export = export;
        _repository = repository;
        _notifications = notifications;
        _vibration = vibration;
        _updates = updates;
        _tracking = tracking;
        _permissions = permissions;
        _dialogs = dialogs;
        _map = map;
        _ticker = ticker;
        _walkSaved = walkSaved;

        _state = tracking.State;
        _isAutoStopOnReturnEnabled = tracking.AutoStopOnReturn;
        _isReturnToStartOn = tracking.IsReturnToStartActive;

        _tracking.StateChanged += OnStateChanged;
        _tracking.StartLocationConfirmed += OnStartLocationConfirmed;
        _tracking.PositionUpdated += OnPositionUpdated;
        _tracking.TrackUpdated += OnTrackUpdated;
        _tracking.ListeningFailed += OnListeningFailed;
        _tracking.AutoStopped += OnAutoStopped;
        _ticker.Tick += OnTick;
        _map.UserMovedMap += OnUserMovedMap;
        _map.MarkerTapped += OnMarkerTapped;
        _map.MapTapped += OnMapTapped;
        _map.ScaleChanged += OnMapScaleChanged;
        _walkSaved.WalkSaved += OnWalkSaved;
        _walkNamed = walkNamed;
        if (_walkNamed is not null)
            _walkNamed.WalkNamed += OnWalkNamed;
        _compass = compass;

        RefreshScaleBar(_map.MetersPerPixel);
        RefreshElevation();
        UpdateCompass();
    }

    public bool IsTracking => State == TrackingState.Tracking;

    /// <summary>True while a walk is being located or recorded; the live stats (time, distance, speed) are hidden when idle.</summary>
    public bool IsStatsVisible => State != TrackingState.Idle;

    /// <summary>True when the walk in progress has enough altitude readings to draw its elevation graph.</summary>
    public bool HasElevationData => Elevation.HasData;

    /// <summary>The recent elevation trend of the walk in progress (up, down, steady, or none when unknown).</summary>
    public ElevationTrend ElevationTrend => Elevation.RecentTrend;

    /// <summary>True while the circular compass display wraps the map.</summary>
    public bool IsCompassOverlayVisible => IsTrackUp && IsTracking;

    /// <summary>True while the large current-elevation and trend overlay is shown over the elevation graph.</summary>
    public bool IsCompassElevationVisible => IsCompassOverlayVisible && HasElevationData;

    /// <summary>True while the small "Now" elevation pill should be drawn on the elevation graph itself (hidden in compass mode where the large overlay takes its place).</summary>
    public bool IsElevationCurrentLabelVisible => !IsCompassOverlayVisible;

    /// <summary>True while the extra stats row with the distance and time back to the start is shown.</summary>
    public bool IsReturnInfoVisible => IsReturnToStartOn && IsTracking;

    public bool IsViewingWalk => WalkDetail is not null;

    public bool IsLivePanelVisible => WalkDetail is null;

    /// <summary>True while there is a live or saved walk that the map can fit on screen.</summary>
    public bool CanZoomToWalk => IsTracking || WalkDetail is not null;

    /// <summary>
    /// True while the map distance legend should be shown: during live tracking or while viewing a saved walk, once
    /// the map has a known ground scale.
    /// </summary>
    public bool IsScaleBarVisible => (IsTracking || WalkDetail is not null) && ScaleBar.HasData;

    /// <summary>True when the walk on show can be saved or shared now.</summary>
    public bool CanExport => _export is not null && WalkDetail is not null && !IsExporting;

    public bool CanShowWalk => State == TrackingState.Idle;

    /// <summary>True when the saved walk on show can be continued from the current location.</summary>
    public bool CanResumeWalk => IsInitialized && WalkDetail is not null && State == TrackingState.Idle;

    public string StartStopText => State switch
    {
        TrackingState.Locating => "Locating...",
        TrackingState.Tracking => "Stop",
        _ when !IsInitialized => "Initializing...",
        _ => "Start",
    };

    /// <summary>
    /// Called when the main page becomes visible (page appearing or app returning to the foreground). Initializes the
    /// page if needed and starts GPS pre-warming so tapping Start gets a fix immediately.
    /// </summary>
    public async Task OnPageVisibleAsync()
    {
        _isPageVisible = true;

        await InitializeAsync();

        if (!_isPageVisible || !IsInitialized)
            return;

        try
        {
            await _tracking.StartWarmupAsync();
        }
        catch (Exception ex) when (LocationErrorMessages.IsLocationException(ex))
        {
            // Pre-warming is best-effort; if location is unavailable, starting a walk will report it.
        }
    }

    /// <summary>
    /// Called when the main page is no longer visible (navigating away or app going to the background). Stops idle GPS
    /// pre-warming without affecting an active walk.
    /// </summary>
    public void OnPageHidden()
    {
        _isPageVisible = false;
        _tracking.StopWarmup();
    }

    /// <summary>
    /// Requests permission and centers the map on the user. Safe to call repeatedly (e.g. every time the page
    /// appears): it does nothing once initialization has succeeded, and retries if a previous attempt failed.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (IsInitialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            if (!await _permissions.RequestLocationWhenInUseAsync())
            {
                await ShowAsync(LocationErrorMessages.PermissionRequired);
                return;
            }

            var location = await _tracking.GetCurrentLocationAsync();
            if (location is null)
            {
                await ShowAsync(LocationErrorMessages.LocationNotDetermined);
                return;
            }

            _currentLocation = location;
            _map.ShowMyLocation(location);

            // The page can appear again (e.g. after a failed first attempt) while a saved walk is on show.
            if (!IsViewingWalk)
                _map.CenterAndZoomTo(location);

            IsInitialized = true;
        }
        catch (Exception ex) when (LocationErrorMessages.IsLocationException(ex))
        {
            await ShowAsync(LocationErrorMessages.ForException(ex, LocationOperation.Initialize));
        }
        finally
        {
            _isInitializing = false;
        }

        if (IsInitialized && !_updateCheckStarted && _updates is not null)
        {
            _updateCheckStarted = true;
            _ = CheckForUpdateSafelyAsync();
        }
    }

    async Task CheckForUpdateSafelyAsync()
    {
        try
        {
            await _updates!.CheckForUpdateAsync();
        }
        catch
        {
            // Update checks are best-effort and must never disrupt startup.
        }
    }

    public void ShowWalk(WalkSummary walk)
    {
        ArgumentNullException.ThrowIfNull(walk);

        if (!CanShowWalk)
            return;

        IsEditingWalkName = false;
        WalkNameDraft = string.Empty;
        SelectedMapPoint = null;
        _shownWalk = walk;
        WalkDetail = WalkDetailSummary.From(walk);
        _map.SetTrack(walk.Points, walk.ResumeIndexes, showFinish: true);
        _map.SetStops(walk.Stops);
        _map.SetUTurns(UTurnDetector.Find(walk.Points, walk.Stops));
        _map.ZoomToFit(walk.Points);
    }

    /// <summary>Turns the title of the open saved walk into an editable field.</summary>
    [RelayCommand]
    void BeginRenameWalk()
    {
        if (WalkDetail is not { } detail || IsEditingWalkName)
            return;

        WalkNameDraft = detail.TitleText;
        IsEditingWalkName = true;
    }

    /// <summary>Applies an inline title edit when the text field loses focus.</summary>
    [RelayCommand]
    async Task CommitWalkNameAsync()
    {
        if (!IsEditingWalkName || _isSavingWalkName || WalkDetail is not { } detail)
            return;

        var name = WalkNameDraft.Trim();
        if (name.Length == 0)
        {
            IsEditingWalkName = false;
            await ShowAsync(HistoryMessages.NameRequired);
            return;
        }

        IsEditingWalkName = false;
        if (name == detail.TitleText)
            return;

        _isSavingWalkName = true;
        try
        {
            if (_walkNamed is null || !await _walkNamed.RenameAsync(detail.WalkId, name))
                await ShowAsync(HistoryMessages.RenameFailed);
        }
        finally
        {
            _isSavingWalkName = false;
        }
    }

    const string ShareImageOption = "Share image";
    const string ShareGpxOption = "Share GPX file";

    /// <summary>Saves an image of the walk on show (map, title, elevation and stats) to the photo library.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    Task SaveImageAsync() => ExportAsync(async (export, walk, detail) =>
    {
        await export.SaveImageAsync(walk, detail);
        await _dialogs.ShowAlertAsync("Image saved", "The walk was saved to your photos.");
    });

    /// <summary>Asks whether to share the walk on show as an image or as a GPX file, then opens the share sheet.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    Task ShareAsync() => ExportAsync(async (export, walk, detail) =>
    {
        var choice = await _dialogs.ShowActionSheetAsync("Share walk", "Cancel", ShareImageOption, ShareGpxOption);
        if (choice == ShareImageOption)
            await export.ShareImageAsync(walk, detail);
        else if (choice == ShareGpxOption)
            await export.ShareGpxAsync(walk);
    });

    async Task ExportAsync(Func<IWalkExportService, WalkSummary, WalkDetailSummary, Task> action)
    {
        if (_export is null || _shownWalk is not { } walk || WalkDetail is not { } detail || IsExporting)
            return;

        IsExporting = true;
        try
        {
            await action(_export, walk with { Name = detail.Name }, detail);
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAlertAsync("Export failed", $"The walk could not be exported. {ex.Message}");
        }
        finally
        {
            IsExporting = false;
        }
    }

    public void DismissWalk(Guid id)
    {
        if (_shownWalk?.Id == id)
            CloseWalk();
    }

    [RelayCommand]
    async Task DeleteWalkAsync()
    {
        if (_repository is null || _shownWalk is not { } walk || _isDeletingWalk)
            return;

        _isDeletingWalk = true;
        try
        {
            var confirmation = HistoryMessages.ConfirmDelete(1, $"\"{WalkDetail?.TitleText ?? "this walk"}\"");
            if (!await TryConfirmAsync(confirmation))
                return;

            try
            {
                await _repository.DeleteAsync([walk.Id]);
                CloseWalk();
            }
            catch (Exception)
            {
                await ShowAsync(HistoryMessages.DeleteFailed);
            }
        }
        finally
        {
            _isDeletingWalk = false;
        }
    }

    async Task<bool> TryConfirmAsync(UserMessage message)
    {
        try
        {
            return await _dialogs.ShowConfirmationAsync(message.Title, message.Body, "Delete", "Cancel");
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Leaves the saved walk, removes its map overlay, and returns the map to the user.</summary>
    [RelayCommand]
    void CloseWalk()
    {
        if (WalkDetail is null)
            return;

        IsEditingWalkName = false;
        WalkNameDraft = string.Empty;
        SelectedMapPoint = null;
        WalkDetail = null;
        _shownWalk = null;
        _map.ClearTrack();

        if (_currentLocation is { } location)
            _map.CenterAndZoomTo(location);
    }

    /// <summary>Called when the page is unloaded. Ends an in-progress walk and stops pre-warming so location updates are released.</summary>
    public void OnUnloaded()
    {
        OnPageHidden();

        if (_tracking.State == TrackingState.Tracking)
            _tracking.Stop();
    }

    [RelayCommand(CanExecute = nameof(IsInitialized))]
    async Task StartStopAsync()
    {
        if (_tracking.State == TrackingState.Tracking)
        {
            _tracking.Stop();
            return;
        }

        await BeginTrackingAsync(() => _tracking.StartAsync());
    }

    /// <summary>
    /// Continues the saved walk on show from the current location instead of starting a new walk: the new track is
    /// appended to the saved one, and the way between the walk's last point and here counts for no time or distance.
    /// If tracking cannot start, the saved walk is shown again so the user can retry.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanResumeWalk))]
    async Task ResumeWalkAsync()
    {
        if (_shownWalk is not { } walk || !CanResumeWalk)
            return;

        _resumingWalk = walk;
        try
        {
            if (!await BeginTrackingAsync(() => _tracking.ResumeAsync(walk)))
                ShowWalk(walk);
        }
        finally
        {
            _resumingWalk = null;
        }
    }

    /// <summary>Asks for the notification permission, then starts tracking with <paramref name="begin"/>. Returns true when tracking started.</summary>
    async Task<bool> BeginTrackingAsync(Func<Task<StartResult>> begin)
    {
        try
        {
            await EnsureNotificationPermissionAsync();

            switch (await begin())
            {
                case StartResult.Started:
                    return true;
                case StartResult.LocationNotConfirmed:
                    await ShowAsync(LocationErrorMessages.GpsNotConfirmed);
                    break;
                case StartResult.ListeningFailedToStart:
                    await ShowAsync(LocationErrorMessages.UpdatesNotStarted);
                    break;
            }
        }
        catch (Exception ex) when (LocationErrorMessages.IsLocationException(ex))
        {
            _tracking.Stop();
            await ShowAsync(LocationErrorMessages.ForException(ex, LocationOperation.Track));
        }

        return false;
    }

    /// <summary>
    /// Asks for the permission the background-tracking notification needs. A denial does not block the walk: the
    /// user is told once per app run that the notification will be hidden, then tracking proceeds.
    /// </summary>
    async Task EnsureNotificationPermissionAsync()
    {
        if (await _permissions.RequestNotificationsAsync() || _notificationWarningShown)
            return;

        _notificationWarningShown = true;
        await ShowAsync(NotificationMessages.PermissionDenied);
    }

    /// <summary>Fits the live or saved walk on the map and resumes following the user during live tracking.</summary>
    [RelayCommand]
    void ZoomToWalk()
    {
        if (IsTracking)
        {
            var points = _tracking.Session.Points;
            if (points.Count == 0)
                return;

            _map.ZoomToFitCenteredOn(points, _currentLocation ?? points[^1]);
            IsLocationLocked = true;
            return;
        }

        if (_shownWalk is { } walk)
            _map.ZoomToFit(walk.Points);
    }

    [RelayCommand(CanExecute = nameof(IsInitialized))]
    async Task RecenterAsync()
    {
        if (IsLocationLocked)
        {
            IsLocationLocked = false;
            return;
        }

        try
        {
            if (IsTracking && _currentLocation is { } trackedLocation)
            {
                _map.CenterOn(trackedLocation);
                IsLocationLocked = true;
                return;
            }

            var location = await _tracking.GetCurrentLocationAsync();
            if (location is null)
                return;

            _currentLocation = location;
            _map.ShowMyLocation(location);
            _map.CenterOn(location);

            if (IsTracking)
                IsLocationLocked = true;
        }
        catch (Exception ex) when (LocationErrorMessages.IsLocationException(ex))
        {
            await ShowAsync(LocationErrorMessages.ForException(ex, LocationOperation.Recenter));
        }
    }

    /// <summary>Switches between north-up and track-up. Entering track-up also follows the user's location.</summary>
    [RelayCommand(CanExecute = nameof(IsTracking))]
    void ToggleOrientation()
    {
        if (IsTrackUp)
        {
            IsTrackUp = false;
            _map.ResetRotation();
            return;
        }

        IsTrackUp = true;
        IsLocationLocked = true;
        if (_currentLocation is { } location)
            _map.CenterOn(location);
        _map.SetRotation(TrackBearing);
    }

    /// <summary>
    /// Turns the way back to the start on or off. Turning it on switches a track-up map to north-up first, works out
    /// the way back, stops the map following the user and zooms once to fit the way back and the user; the map is
    /// not zoomed again afterwards.
    /// </summary>
    [RelayCommand(CanExecute = nameof(IsTracking))]
    void ToggleReturnToStart()
    {
        if (IsReturnToStartOn)
        {
            ClearReturnToStart();
            return;
        }

        IsReturnToStartOn = true;

        if (IsTrackUp)
        {
            IsTrackUp = false;
            _map.ResetRotation();
        }

        RefreshReturnRoute();
        IsLocationLocked = false;

        var view = new List<Location>(_returnRoute.Points);
        if (_currentLocation is { } location)
            view.Add(location);

        _map.ZoomToFit(view);
    }

    /// <summary>Turns the way back to the start off: removes it from the map and the stats, and forgets it.</summary>
    void ClearReturnToStart()
    {
        if (!IsReturnToStartOn)
            return;

        IsReturnToStartOn = false;
        _returnRoute = ReturnRoute.Empty;
        _returnRouteSession = null;
        ReturnDistanceText = NoReturnText;
        ReturnTimeText = NoReturnText;
        ReturnArrivalText = NoReturnText;
        _map.ClearReturnRoute();
    }

    /// <summary>Works out the way back again when the track has changed, draws it, and refreshes its estimates.</summary>
    void RefreshReturnRoute()
    {
        if (!IsReturnToStartOn)
            return;

        var session = _tracking.Session;
        if (!ReferenceEquals(session, _returnRouteSession) || session.Version != _returnRouteVersion)
        {
            _returnRoute = session.GetReturnRoute();
            _returnRouteSession = session;
            _returnRouteVersion = session.Version;
            _map.SetReturnRoute(_returnRoute.Points);
        }

        RefreshReturnEstimate();
    }

    void RefreshReturnEstimate()
    {
        if (!IsReturnToStartOn)
            return;

        if (_tracking.Session.EstimateReturn() is not { } estimate)
        {
            ReturnDistanceText = NoReturnText;
            ReturnTimeText = NoReturnText;
            ReturnArrivalText = NoReturnText;
            return;
        }

        ReturnDistanceText = DistanceFormatter.Format(estimate.Meters, DisplayUnit);
        ReturnTimeText = DurationFormatter.FormatApproximate(estimate.Duration);
        ReturnArrivalText = DurationFormatter.FormatArrivalTime(estimate.Arrival);
    }

    void OnStateChanged(object? sender, EventArgs e)
    {
        State = _tracking.State;
        IsLocationLocked = State == TrackingState.Tracking;
        IsAutoStopOnReturnEnabled = _tracking.AutoStopOnReturn;

        if (State != TrackingState.Tracking)
        {
            _bearing.Reset();
            TrackBearing = 0;
            if (IsTrackUp)
            {
                IsTrackUp = false;
                _map.ResetRotation();
            }

            ClearReturnToStart();
        }

        // A walk starting always takes over the page, whatever was on show.
        if (State != TrackingState.Idle)
        {
            SelectedMapPoint = null;
            if (WalkDetail is not null)
            {
                WalkDetail = null;
                _shownWalk = null;

                if (_resumingWalk is null)
                    RefreshTrack();
            }
        }

        if (State == TrackingState.Tracking)
            _ticker.Start(StatsRefreshInterval);
        else
            _ticker.Stop();

        RefreshElevation();
        RefreshStats();
        UpdateCompass();
    }

    /// <summary>
    /// Reads the compass only while tracking, so the location marker is an arrow then and a dot otherwise. The marker
    /// stays a dot until the first heading arrives, and always on devices without a compass.
    /// </summary>
    void UpdateCompass()
    {
        if (_compass is null)
            return;

        var shouldRun = State == TrackingState.Tracking && _compass.IsSupported;
        if (shouldRun == _isCompassRunning)
            return;

        _isCompassRunning = shouldRun;
        if (shouldRun)
        {
            _compass.HeadingChanged += OnHeadingChanged;
            _compass.Start();
        }
        else
        {
            StopCompass();
        }
    }

    void StopCompass()
    {
        if (_compass is null)
            return;

        _isCompassRunning = false;
        _compass.HeadingChanged -= OnHeadingChanged;
        _compass.Stop();
        _map.ClearHeading();
    }

    void OnHeadingChanged(object? sender, double heading)
    {
        if (State == TrackingState.Tracking)
            _map.ShowHeading(heading);
    }

    void OnStartLocationConfirmed(object? sender, Location location)
    {
        _currentLocation = location;
        _map.ShowMyLocation(location);
        _map.CenterOn(location);
    }

    void OnPositionUpdated(object? sender, Location location)
    {
        _currentLocation = location;
        _map.ShowMyLocation(location);

        // Standing still or loitering is no motion, so it must not turn a track-up map.
        if (!_tracking.Session.IsStopped && _bearing.Add(location) && _bearing.Bearing is { } bearing)
        {
            var delta = Math.Abs(((bearing - TrackBearing) % 360 + 540) % 360 - 180);
            if (delta >= MinRotationDegrees)
            {
                TrackBearing = bearing;
                if (IsTrackUp)
                    _map.SetRotation(bearing);
            }
        }

        if (IsLocationLocked)
            _map.CenterOn(location);

        RefreshSpeed();
    }

    void OnUserMovedMap(object? sender, EventArgs e) => IsLocationLocked = false;

    void OnMapScaleChanged(object? sender, double? metersPerPixel) => RefreshScaleBar(metersPerPixel);

    void RefreshScaleBar(double? metersPerPixel) =>
        ScaleBar = metersPerPixel is { } scale
            ? MapScaleBar.Calculate(scale, MapScaleBar.DefaultMaxWidthPixels, DisplayUnit)
            : MapScaleBar.Empty;

    // Tapping the map outside the point details closes them, like their close button.
    void OnMapTapped(object? sender, EventArgs e) => SelectedMapPoint = null;

    void OnMarkerTapped(object? sender, MapMarker marker)
    {
        IReadOnlyList<Location> points;
        IReadOnlyList<int> resumeIndexes;
        DateTimeOffset startedAt;

        if (_shownWalk is { } walk)
        {
            points = walk.Points;
            resumeIndexes = walk.ResumeIndexes;
            startedAt = walk.StartedAt;
        }
        else if (State != TrackingState.Idle)
        {
            points = _tracking.Session.Points;
            resumeIndexes = _tracking.Session.ResumeIndexes;
            startedAt = _tracking.Session.StartedAt ?? marker.OccurredAt;
        }
        else
        {
            return;
        }

        if (points.Count == 0)
            return;

        var pointIndex = ClosestPointIndex(points, marker.Location, marker.OccurredAt);
        var distanceMeters = WalkedDistanceTo(points, resumeIndexes, pointIndex);

        var elapsed = RunningTimeAt(points, resumeIndexes, startedAt, marker.OccurredAt);

        SelectedMapPoint = new MapPointDetail(
            MarkerTitle(marker.Kind),
            DurationFormatter.Format(elapsed),
            DistanceFormatter.Format(distanceMeters, DisplayUnit),
            marker.StopDuration is { } stopDuration ? DurationFormatter.Format(stopDuration) : null,
            marker.Location);
    }

    // The time the walk was recording when occurredAt came: the time since it started minus the time spent in each gap of
    // a resumed walk, from the last point before the walk was stopped to the first point after it was resumed.
    static TimeSpan RunningTimeAt(
        IReadOnlyList<Location> points,
        IReadOnlyList<int> resumeIndexes,
        DateTimeOffset startedAt,
        DateTimeOffset occurredAt)
    {
        var elapsed = occurredAt - startedAt;

        foreach (var index in TrackSections.ValidIndexes(points.Count, resumeIndexes))
        {
            var gapStart = points[index - 1].Timestamp;
            var gapEnd = points[index].Timestamp < occurredAt ? points[index].Timestamp : occurredAt;
            if (gapEnd > gapStart)
                elapsed -= gapEnd - gapStart;
        }

        return elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed;
    }

    // The distance walked from the first point to the one at pointIndex; the gaps of a resumed walk cover no distance.
    static double WalkedDistanceTo(IReadOnlyList<Location> points, IReadOnlyList<int> resumeIndexes, int pointIndex)
    {
        var gapEnds = TrackSections.ValidIndexes(points.Count, resumeIndexes).ToHashSet();

        double distanceMeters = 0;
        for (var i = 1; i <= pointIndex; i++)
        {
            if (!gapEnds.Contains(i))
                distanceMeters += points[i - 1].DistanceMetersTo(points[i]);
        }

        return distanceMeters;
    }

    static int ClosestPointIndex(IReadOnlyList<Location> points, Location target, DateTimeOffset occurredAt)
    {
        var closest = 0;
        var closestDistance = double.MaxValue;
        var foundBeforeOccurrence = false;
        for (var i = 0; i < points.Count; i++)
        {
            if (points[i].Timestamp > occurredAt)
                continue;

            var distance = points[i].DistanceMetersTo(target);
            if (distance >= closestDistance)
                continue;

            closest = i;
            closestDistance = distance;
            foundBeforeOccurrence = true;
        }

        if (foundBeforeOccurrence)
            return closest;

        for (var i = 0; i < points.Count; i++)
        {
            var distance = points[i].DistanceMetersTo(target);
            if (distance >= closestDistance)
                continue;

            closest = i;
            closestDistance = distance;
        }

        return closest;
    }

    static string MarkerTitle(MapMarkerKind kind) => kind switch
    {
        MapMarkerKind.Stop => "Stop",
        MapMarkerKind.UTurn => "U-turn",
        _ => "Point",
    };

    [RelayCommand]
    void DismissMapPoint() => SelectedMapPoint = null;

    [RelayCommand]
    async Task OpenMapPointAsync()
    {
        if (SelectedMapPoint is not { } point)
            return;

        try
        {
            if (!await Map.TryOpenAsync(point.Location, new MapLaunchOptions { Name = point.Title }))
                await _dialogs.ShowAlertAsync("Map unavailable", "The point could not be opened in the system map app.");
        }
        catch (Exception ex)
        {
            await _dialogs.ShowAlertAsync("Map unavailable", $"The point could not be opened in the system map app. {ex.Message}");
        }
    }

    // Raised once a finished walk is stored. ShowWalk ignores it while a new walk is already under way; a walk the user
    // has opened meanwhile (the save can be delayed by a retry) is not replaced.
    void OnWalkSaved(object? sender, WalkSummary walk)
    {
        if (IsViewingWalk)
            return;

        ShowWalk(walk);
    }

    // Only the name of the walk on screen changes; the map and stats stay as they are.
    void OnWalkNamed(object? sender, WalkSummary walk)
    {
        if (WalkDetail is { } detail && detail.WalkId == walk.Id)
        {
            _shownWalk = walk;
            WalkNameDraft = walk.Name ?? string.Empty;
            WalkDetail = detail with { Name = walk.Name };
        }
    }

    void OnTrackUpdated(object? sender, EventArgs e)
    {
        RefreshTrack();
        RefreshElevation();
        RefreshStats();
    }

    void RefreshTrack()
    {
        var points = _tracking.Session.Points;
        if (points.Count < 2)
            _map.ClearTrack();
        else
            _map.SetTrack(points, _tracking.Session.ResumeIndexes, showFinish: false);

        _map.SetStops(_tracking.Session.Stops);
        _map.SetUTurns(LiveUTurns());
    }

    IReadOnlyList<Location> LiveUTurns()
    {
        var session = _tracking.Session;
        if (!ReferenceEquals(session, _liveUTurnsSession) || session.Version != _liveUTurnsVersion)
        {
            _liveUTurns = UTurnDetector.Find(session.Points, session.Stops);
            _liveUTurnsSession = session;
            _liveUTurnsVersion = session.Version;
        }

        return _liveUTurns;
    }

    void RefreshElevation()
    {
        // While locating there is no track yet.
        var profile = State == TrackingState.Locating
            ? ElevationProfile.Empty
            : ElevationProfile.From(_tracking.Session.Points, _tracking.Session.ResumeIndexes);

        Elevation = profile;

        if (profile.HasData)
        {
            MinElevationText = ElevationFormatter.Format(profile.MinMeters);
            MaxElevationText = ElevationFormatter.Format(profile.MaxMeters);
            CurrentElevationText = ElevationFormatter.Format(profile.Samples[^1].ElevationMeters);
        }
        else
        {
            MinElevationText = ElevationFormatter.NoElevationText;
            MaxElevationText = ElevationFormatter.NoElevationText;
            CurrentElevationText = ElevationFormatter.NoElevationText;
        }
    }

    async void OnListeningFailed(object? sender, GeolocationError error) =>
        await ShowAsync(LocationErrorMessages.TrackingStopped(error));

    async void OnAutoStopped(object? sender, WalkSummary walk)
    {
        try
        {
            _vibration?.Vibrate(AutoStopVibrationDuration);
        }
        catch (Exception)
        {
            // Adapters must not throw, but a vibration failure must not prevent the notification.
        }

        var message = WalkMessages.AutoStopped(walk, DisplayUnit);
        if (TryNotify(message, AutoStopNotificationId))
            return;

        try
        {
            await ShowAsync(message);
        }
        catch (Exception)
        {
            // Runs from an event handler: never let an alert failure escape.
        }
    }

    bool TryNotify(UserMessage message, int notificationId)
    {
        if (_notifications is null)
            return false;

        try
        {
            return _notifications.TryNotify(message, notificationId);
        }
        catch (Exception)
        {
            // Adapters must not throw, but fall back to the alert rather than drop the notice.
            return false;
        }
    }

    void OnTick(object? sender, EventArgs e) => RefreshStats();

    void RefreshStats()
    {
        var session = _tracking.Session;
        ElapsedText = DurationFormatter.Format(session.Elapsed);
        DistanceText = DistanceFormatter.Format(session.TotalMeters, DisplayUnit);
        RefreshSpeed();
        RefreshReturnRoute();
    }

    void RefreshSpeed()
    {
        var speed = _tracking.Session.CurrentSpeedMetersPerSecond;
        SpeedText = SpeedFormatter.FormatOrPlaceholder(speed, DisplayUnit);
        WholeSpeedText = SpeedFormatter.FormatWholeOrEmpty(speed, DisplayUnit);
    }

    Task ShowAsync(UserMessage message) => _dialogs.ShowAlertAsync(message.Title, message.Body);

    public void Dispose()
    {
        _tracking.StateChanged -= OnStateChanged;
        _tracking.StartLocationConfirmed -= OnStartLocationConfirmed;
        _tracking.PositionUpdated -= OnPositionUpdated;
        _tracking.TrackUpdated -= OnTrackUpdated;
        _tracking.ListeningFailed -= OnListeningFailed;
        _tracking.AutoStopped -= OnAutoStopped;
        _ticker.Tick -= OnTick;
        _map.UserMovedMap -= OnUserMovedMap;
        _map.MarkerTapped -= OnMarkerTapped;
        _map.MapTapped -= OnMapTapped;
        _map.ScaleChanged -= OnMapScaleChanged;
        _walkSaved.WalkSaved -= OnWalkSaved;
        if (_walkNamed is not null)
            _walkNamed.WalkNamed -= OnWalkNamed;
        if (_isCompassRunning)
            StopCompass();
        if (_isPageVisible)
            OnPageHidden();
        _ticker.Stop();
    }
}
