using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary><see cref="ICompassService"/> backed by the MAUI compass sensor.</summary>
public sealed class MauiCompassService : ICompassService
{
    const double MinHeadingChangeDegrees = 2;
    static readonly TimeSpan MinInterval = TimeSpan.FromMilliseconds(100);

    readonly ICompass _compass;
    double? _lastHeading;
    DateTime _lastRaised;

    public MauiCompassService()
        : this(Compass.Default)
    {
    }

    public MauiCompassService(ICompass compass)
    {
        _compass = compass;
    }

    public event EventHandler<double>? HeadingChanged;

    public bool IsSupported => _compass.IsSupported;

    public void Start()
    {
        if (!IsSupported || _compass.IsMonitoring)
            return;

        _lastHeading = null;
        _compass.ReadingChanged += OnReadingChanged;
        try
        {
            _compass.Start(SensorSpeed.UI, applyLowPassFilter: true);
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or InvalidOperationException)
        {
            _compass.ReadingChanged -= OnReadingChanged;
        }
    }

    public void Stop()
    {
        _compass.ReadingChanged -= OnReadingChanged;

        if (!_compass.IsMonitoring)
            return;

        try
        {
            _compass.Stop();
        }
        catch (Exception ex) when (ex is FeatureNotSupportedException or InvalidOperationException)
        {
        }
    }

    void OnReadingChanged(object? sender, CompassChangedEventArgs e)
    {
        var heading = e.Reading.HeadingMagneticNorth;
        if (!double.IsFinite(heading))
            return;

        heading = ((heading % 360) + 360) % 360;

        var now = DateTime.UtcNow;
        if (_lastHeading is { } last)
        {
            var delta = Math.Abs(heading - last);
            delta = Math.Min(delta, 360 - delta);
            if (delta < MinHeadingChangeDegrees || now - _lastRaised < MinInterval)
                return;
        }

        _lastHeading = heading;
        _lastRaised = now;

        MainThread.BeginInvokeOnMainThread(() => HeadingChanged?.Invoke(this, heading));
    }
}
