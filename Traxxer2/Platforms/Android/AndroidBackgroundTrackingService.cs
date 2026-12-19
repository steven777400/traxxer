using Android.Content;
using Android.Util;
using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IBackgroundTrackingService"/> that runs <see cref="TrackingForegroundService"/> for the duration of a
/// walk. Failures are logged and swallowed: tracking continues, just without background protection.
/// </summary>
public sealed class AndroidBackgroundTrackingService : IBackgroundTrackingService
{
    const string LogTag = "Traxxer2";

    public void Start()
    {
        try
        {
            TrackingForegroundService.CancelPendingStop();
            var context = Platform.AppContext;
            context.StartForegroundService(new Intent(context, typeof(TrackingForegroundService)));
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not start the tracking foreground service: {ex}");
        }
    }

    public void Refresh()
    {
        try
        {
            TrackingForegroundService.RefreshIfRunning();
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not refresh the tracking foreground service: {ex}");
        }
    }

    public void Stop()
    {
        try
        {
            TrackingForegroundService.CancelPendingStop();
            var context = Platform.AppContext;
            context.StopService(new Intent(context, typeof(TrackingForegroundService)));
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not stop the tracking foreground service: {ex}");
        }
    }

    public void StopAfter(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            Stop();
            return;
        }

        try
        {
            if (!TrackingForegroundService.TryStopAfter(delay))
                Stop();
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not schedule stopping the tracking foreground service: {ex}");
        }
    }
}
