namespace Traxxer2.Core.Abstractions;

/// <summary>Periodic callback raised on the UI thread, used to refresh elapsed time while tracking.</summary>
public interface IUiTicker
{
    event EventHandler? Tick;

    /// <summary>Starts (or restarts) ticking at the given interval.</summary>
    void Start(TimeSpan interval);

    /// <summary>Stops ticking. Safe to call when not started.</summary>
    void Stop();
}
