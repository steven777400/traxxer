using Microsoft.Maui.Devices.Sensors;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Tracking.Filters;

namespace Traxxer2.Core.Tracking;

public sealed class TrackingService : ITrackingService
{
    static readonly TimeSpan MaxClockSkew = TimeSpan.FromSeconds(5);

    readonly ILocationService _locationService;
    readonly IScreenWakeService _screenWake;
    readonly IBackgroundTrackingService _background;
    readonly LocationFilterPipeline _filters;
    readonly TrackingOptions _options;
    readonly TimeProvider _timeProvider;
    bool _isReturnToStartActive;
    bool _isSubscribed;
    bool _warmupRequested;
    Task<bool>? _startingListeningTask;
    TaskCompletionSource<StartFixOutcome>? _pendingStartFix;
    Location? _warmLocation;
    long? _warmLocationReceivedAt;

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
        cancellationToken.ThrowIfCancellationRequested();

        if (TryGetFreshWarmLocation() is { } warm)
            return warm;

        var location = await _locationService.GetLocationAsync(_options.CurrentLocationTimeout, cancellationToken);
        if (location is not null)
        {
            if (IsAccurate(location))
                RecordWarmLocation(location);

            return location;
        }

        return await _locationService.GetLastKnownLocationAsync();
    }

    public async Task StartWarmupAsync()
    {
        _warmupRequested = true;

        if (State != TrackingState.Idle)
            return;

        try
        {
            var started = await EnsureListeningAsync();
            if (!started && State == TrackingState.Idle)
                _warmupRequested = false;

            // StopWarmup may have been called while StartListeningAsync was in flight.
            if (started && !_warmupRequested && State == TrackingState.Idle)
                StopListeningAndUnsubscribe();
        }
        catch
        {
            if (State == TrackingState.Idle)
                _warmupRequested = false;

            throw;
        }
    }

    public void StopWarmup()
    {
        _warmupRequested = false;

        if (State == TrackingState.Idle)
            StopListeningAndUnsubscribe();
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
            cancellationToken.ThrowIfCancellationRequested();

            var startLocation = await TryGetRecentCachedFixAsync(cancellationToken);

            TaskCompletionSource<StartFixOutcome>? pending = null;
            if (startLocation is null)
            {
                pending = new TaskCompletionSource<StartFixOutcome>();
                _pendingStartFix = pending;
            }

            if (!await EnsureListeningAsync())
                return StartResult.ListeningFailedToStart;

            if (startLocation is null)
            {
                var outcome = await WaitForAccurateFixAsync(pending!, cancellationToken);
                if (outcome.ListeningFailed)
                    return StartResult.ListeningFailedToStart;

                if (outcome.Location is null)
                    return StartResult.LocationNotConfirmed;

                startLocation = outcome.Location;
            }

            StartLocationConfirmed?.Invoke(this, startLocation);

            // A resumed walk keeps its track on the map; it is announced once the session holds it.
            if (resumeFrom is null)
            {
                TrackUpdated?.Invoke(this, EventArgs.Empty);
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
                Teardown(keepWarmup: false);
        }
    }

    public void Stop() => Stop(keepWarmup: _warmupRequested);

    void Stop(bool keepWarmup)
    {
        var summary = Session.IsActive ? Session.Stop() : null;

        Teardown(keepWarmup);

        if (summary is not null)
            WalkFinished?.Invoke(this, summary);
    }

    void Teardown(bool keepWarmup, bool stopBackground = true)
    {
        var pending = _pendingStartFix;
        _pendingStartFix = null;
        pending?.TrySetResult(StartFixOutcome.TimedOut);

        if (!keepWarmup || !_locationService.IsListening || !_isSubscribed)
        {
            _warmupRequested = false;
            StopListeningAndUnsubscribe();
        }

        _isReturnToStartActive = false;
        if (stopBackground)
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

    Task<bool> EnsureListeningAsync()
    {
        if (_locationService.IsListening && _isSubscribed)
            return Task.FromResult(true);

        if (_startingListeningTask is { } inFlight)
            return inFlight;

        return StartListeningCoreAsync();
    }

    async Task<bool> StartListeningCoreAsync()
    {
        SubscribeLocationEvents();

        Task<bool>? task = null;
        try
        {
            task = _locationService.StartListeningAsync(_options.ListeningInterval);
            _startingListeningTask = task;

            var started = await task;
            if (!started)
                UnsubscribeLocationEvents();

            return started;
        }
        catch
        {
            UnsubscribeLocationEvents();
            throw;
        }
        finally
        {
            if (task is not null && ReferenceEquals(_startingListeningTask, task))
                _startingListeningTask = null;
        }
    }

    void SubscribeLocationEvents()
    {
        if (_isSubscribed)
            return;

        _locationService.LocationChanged += OnLocationChanged;
        _locationService.ListeningFailed += OnListeningFailed;
        _isSubscribed = true;
    }

    void UnsubscribeLocationEvents()
    {
        if (!_isSubscribed)
            return;

        _locationService.LocationChanged -= OnLocationChanged;
        _locationService.ListeningFailed -= OnListeningFailed;
        _isSubscribed = false;
    }

    void StopListeningAndUnsubscribe()
    {
        UnsubscribeLocationEvents();

        if (_locationService.IsListening)
            _locationService.StopListening();
    }

    async Task<Location?> TryGetRecentCachedFixAsync(CancellationToken cancellationToken)
    {
        if (TryGetFreshWarmLocation() is { } warm)
            return warm;

        if (_options.StartFixMaxAge <= TimeSpan.Zero)
            return null;

        var lastKnown = await _locationService.GetLastKnownLocationAsync();
        cancellationToken.ThrowIfCancellationRequested();

        return lastKnown is not null && IsAccurate(lastKnown) && IsFreshFix(lastKnown)
            ? lastKnown
            : null;
    }

    async Task<StartFixOutcome> WaitForAccurateFixAsync(
        TaskCompletionSource<StartFixOutcome> pending,
        CancellationToken cancellationToken)
    {
        try
        {
            if (pending.Task.IsCompleted)
                return await pending.Task;

            cancellationToken.ThrowIfCancellationRequested();

            using var timer = _timeProvider.CreateTimer(
                static state => ((TaskCompletionSource<StartFixOutcome>)state!).TrySetResult(StartFixOutcome.TimedOut),
                pending,
                _options.ConfirmedLocationTimeout,
                Timeout.InfiniteTimeSpan);

            using var cancellation = cancellationToken.Register(
                static (state, ct) => ((TaskCompletionSource<StartFixOutcome>)state!).TrySetCanceled(ct),
                pending);

            return await pending.Task;
        }
        finally
        {
            if (ReferenceEquals(_pendingStartFix, pending))
                _pendingStartFix = null;
        }
    }

    bool IsAccurate(Location location) =>
        location.Accuracy is not { } accuracy || accuracy <= _options.MaxAccuracyMeters;

    bool IsFreshFix(Location location)
    {
        if (_options.StartFixMaxAge <= TimeSpan.Zero)
            return false;

        var age = _timeProvider.GetUtcNow() - location.Timestamp;
        return age >= -MaxClockSkew && age <= _options.StartFixMaxAge;
    }

    void RecordWarmLocation(Location location)
    {
        _warmLocation = location;
        _warmLocationReceivedAt = _timeProvider.GetTimestamp();
    }

    Location? TryGetFreshWarmLocation()
    {
        if (_warmLocation is not { } location || _warmLocationReceivedAt is not { } receivedAt)
            return null;

        if (_options.StartFixMaxAge <= TimeSpan.Zero || !IsAccurate(location))
            return null;

        if (_timeProvider.GetElapsedTime(receivedAt) > _options.StartFixMaxAge)
            return null;

        return IsFreshFix(location) ? location : null;
    }

    void OnLocationChanged(object? sender, Location location)
    {
        if (IsAccurate(location))
            RecordWarmLocation(location);

        switch (State)
        {
            case TrackingState.Locating:
                if (IsAccurate(location))
                {
                    var pending = _pendingStartFix;
                    _pendingStartFix = null;
                    pending?.TrySetResult(StartFixOutcome.Confirmed(location));
                }
                return;

            case TrackingState.Tracking:
                ProcessTrackingLocation(location);
                return;
        }
    }

    void ProcessTrackingLocation(Location location)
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

        Teardown(keepWarmup: _warmupRequested, stopBackground: false);

        try
        {
            WalkFinished?.Invoke(this, summary);
            AutoStopped?.Invoke(this, summary);
        }
        finally
        {
            // Keep the foreground service alive until the completion vibration finishes; on Android, leaving
            // foreground-service state while the screen is off ignores or cancels app-initiated vibration.
            if (State == TrackingState.Idle)
            {
                if (_options.AutoStopBackgroundStopDelay > TimeSpan.Zero)
                    _background.StopAfter(_options.AutoStopBackgroundStopDelay);
                else
                    _background.Stop();
            }
        }
    }

    void OnListeningFailed(object? sender, GeolocationError error)
    {
        switch (State)
        {
            case TrackingState.Idle:
                _warmupRequested = false;
                StopListeningAndUnsubscribe();
                return;

            case TrackingState.Locating:
                var pending = _pendingStartFix;
                _pendingStartFix = null;
                pending?.TrySetResult(StartFixOutcome.Failed);
                return;

            case TrackingState.Tracking:
                Stop(keepWarmup: false);
                ListeningFailed?.Invoke(this, error);
                return;
        }
    }

    readonly record struct StartFixOutcome(Location? Location, bool ListeningFailed)
    {
        public static StartFixOutcome TimedOut => default;
        public static StartFixOutcome Failed => new(null, ListeningFailed: true);
        public static StartFixOutcome Confirmed(Location location) => new(location, ListeningFailed: false);
    }
}
