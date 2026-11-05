namespace Traxxer2.Core.Abstractions;

/// <summary>The device compass, used to point the "my location" marker the way the user is facing.</summary>
public interface ICompassService
{
    /// <summary>False when the device has no compass; <see cref="Start"/> then does nothing.</summary>
    bool IsSupported { get; }

    /// <summary>Raised on the UI thread with the heading in degrees clockwise from north (0 to 360).</summary>
    event EventHandler<double>? HeadingChanged;

    /// <summary>Starts reading the compass. Safe to call when already started.</summary>
    void Start();

    /// <summary>Stops reading the compass. Safe to call when not started.</summary>
    void Stop();
}
