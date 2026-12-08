using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tracking;

public sealed class TrackingService : ITrackingService
{
    readonly ILocationService _locationService;
    readonly IScreenWakeService _screenWake;
    readonly IBackgroundTrackingService _background;
    readonly LocationFilterPipeline _filters;
    readonly TrackingOptions _options;
    readonly TimeProvider _timeProvider;
    bool _isReturnToStartActive;

    public TrackingService(
        ILocationService locationService,
        IScreenWakeService screenWake,
        IBackgroundTrackingService background,
        LocationFilterPipeline filters,
        TrackingOptions options,
        TimeProvider timeProvider)
    {
        _locationService = locationService;
        _screenWake = screenWake;
        _background = background;
        _filters = filters;
        _options = options;
        _timeProvider = timeProvider;

        Session = CreateSession();
    }

    public TrackingState State { get; private set; }

    public TrackingSession Session { get; private set; }

    public bool AutoStopOnReturn { get; set; } = true;

    public bool IsReturnToStartActive
    {
        get => _isReturnToStartActive;
        set
        {
            if (_isReturnToStartActive == value)
                return;

            _isReturnToStartActive = value;
            if (State == TrackingState.Tracking)
                _background.Refresh();
        }
    }

    public event EventHandler? StateChanged;
    public event EventHandler<Location>? StartLocationConfirmed;
    public event EventHandler<Location>? PositionUpdated;
    public event EventHandler? TrackUpdated;
    public event EventHandler<GeolocationError>? ListeningFailed;
    public event EventHandler<WalkSummary>? WalkFinished;
    public event EventHandler<WalkSummary>? AutoStopped;

    public async Task<Location?> GetCurrentLocationAsync(CancellationToken cancellationToken = default)
    {
        var location = await _locationService.GetLocationAsync(_options.CurrentLocationTimeout, cancellationToken);
        return location ?? await _locationService.GetLastKnownLocationAsync();
    }

    public Task<StartResult> StartAsync(CancellationToken cancellationToken = default) =>
        BeginAsync(resumeFrom: null, cancellationToken);

    public Task<StartResult> ResumeAsync(WalkSummary walk, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(walk);

        return BeginAsync(walk, cancellationToken);
    }

    async Task<StartResult> BeginAsync(WalkSummary? resumeFrom, CancellationToken cancellationToken)
    {
        if (State != TrackingState.Idle)
            throw new InvalidOperationException($"Cannot start while {State}.");

        // Replaced before Locating is announced, so nothing of the previous walk is shown while the fix is awaited.
        Session = CreateSession();

        SetState(TrackingState.Locating);

        var started = false;
        try
        {
            var startLocation = await GetConfirmedLocationAsync(cancellationToken);
            if (startLocation is null)
                return StartResult.LocationNotConfirmed;

            StartLocationConfirmed?.Invoke(this, startLocation);

            // A resumed walk keeps its track on the map; it is announced once the session holds it.
            if (resumeFrom is null)
                TrackUpdated?.Invoke(this, EventArgs.Empty);

            _locationService.LocationChanged += OnLocationChanged;
            _locationService.ListeningFailed += OnListeningFailed;

            if (!await _locationService.StartListeningAsync(_options.ListeningInterval))
                return StartResult.ListeningFailedToStart;

            if (resumeFrom is null)
            {
                Session.Start(startLocation);
            }
            else
            {
                Session.Resume(resumeFrom, startLocation);
                TrackUpdated?.Invoke(this, EventArgs.Empty);
            }

            _screenWake.KeepScreenOn = true;
            _isReturnToStartActive = false;
            _background.Start();
            AutoStopOnReturn = true;

            started = true;
            SetState(TrackingState.Tracking);
            return StartResult.Started;
        }
        finally
        {
            if (!started)
                Teardown();
        }
    }

    public void Stop()
    {
        var summary = Session.IsActive ? Session.Stop() : null;

        Teardown();

        if (summary is not null)
            WalkFinished?.Invoke(this, summary);
    }

    void Teardown()
    {
        _locationService.LocationChanged -= OnLocationChanged;
        _locationService.ListeningFailed -= OnListeningFailed;

        if (_locationService.IsListening)
            _locationService.StopListening();

        _isReturnToStartActive = false;
        _background.Stop();
        _screenWake.KeepScreenOn = false;
        SetState(TrackingState.Idle);
    }

    TrackingSession CreateSession() => new(_filters, _timeProvider, _options);

    void SetState(TrackingState state)
    {
        if (State == state)
            return;

        State = state;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    async Task<Location?> GetConfirmedLocationAsync(CancellationToken cancellationToken)
    {
        var startedAt = _timeProvider.GetTimestamp();

        while (_timeProvider.GetElapsedTime(startedAt) < _options.ConfirmedLocationTimeout)
        {
            var location = await _locationService.GetLocationAsync(
                _options.ConfirmedLocationAttemptTimeout, cancellationToken);

            if (location is not null && (location.Accuracy is not { } accuracy || accuracy <= _options.MaxAccuracyMeters))
                return location;

            await Task.Delay(_options.ConfirmedLocationRetryDelay, _timeProvider, cancellationToken);
        }

        return null;
    }

    void OnLocationChanged(object? sender, Location location)
    {
        var versionBefore = Session.Version;
        var decision = Session.Process(location);
        if (decision == LocationDecision.Reject)
            return;

        PositionUpdated?.Invoke(this, location);

        // A stop beginning takes points back off the track without adding any, so the decision alone is not enough.
        if (decision == LocationDecision.AddToTrack || Session.Version != versionBefore)
            TrackUpdated?.Invoke(this, EventArgs.Empty);

        if (AutoStopOnReturn && Session.HasReturnedToStart)
            AutoStop();
    }

    void AutoStop()
    {
        if (!Session.IsActive)
            return;

        var summary = Session.Stop();

        Teardown();

        WalkFinished?.Invoke(this, summary);
        AutoStopped?.Invoke(this, summary);
    }

    void OnListeningFailed(object? sender, GeolocationError error)
    {
        if (State != TrackingState.Tracking)
            return;

        Stop();
        ListeningFailed?.Invoke(this, error);
    }
}
