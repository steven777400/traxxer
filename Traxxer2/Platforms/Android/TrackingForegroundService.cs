using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Util;
using Microsoft.Extensions.DependencyInjection;
using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Services;

/// <summary>
/// Foreground service that keeps the process (and so location updates) alive while a walk is tracked. It shows an
/// ongoing notification with the walk's elapsed time and distance and refreshes it periodically. The service holds
/// no walk state of its own: it reads <see cref="ITrackingService"/> from the app's DI container on the main thread.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeLocation)]
public class TrackingForegroundService : Service
{
    const string LogTag = "Traxxer2";
    // A channel's importance cannot be raised once created, so lock-screen visibility needed a new channel ID.
    const string ChannelId = "walk_tracking_v2";
    const string LegacyChannelId = "walk_tracking";
    const int NotificationId = 1001;
    static readonly TimeSpan DefaultRefreshInterval = TimeSpan.FromSeconds(5);

    static TrackingForegroundService? s_running;

    Handler? _handler;
    Java.Lang.Runnable? _refresh;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        try
        {
            EnsureNotificationChannel();

            // Must be called promptly after StartForegroundService, so do it before anything else.
            StartForeground(NotificationId, BuildNotification(GetTracking()), ForegroundService.TypeLocation);

            s_running = this;

            _handler ??= new Handler(Looper.MainLooper!);
            _refresh ??= new Java.Lang.Runnable(Refresh);
            _handler.RemoveCallbacks(_refresh);
            _handler.PostDelayed(_refresh, (long)RefreshInterval.TotalMilliseconds);
        }
        catch (Exception ex)
        {
            // Tracking carries on without background mode; the walk is not affected.
            Log.Warn(LogTag, $"Could not enter foreground service mode: {ex}");
            StopSelf();
        }

        // The walk lives in process memory, so there is nothing for the system to restart after a kill.
        return StartCommandResult.NotSticky;
    }

    public override void OnDestroy()
    {
        if (ReferenceEquals(s_running, this))
            s_running = null;

        if (_handler is not null && _refresh is not null)
            _handler.RemoveCallbacks(_refresh);

        StopForeground(StopForegroundFlags.Remove);
        base.OnDestroy();
    }

    internal static void RefreshIfRunning() => s_running?.RefreshNow();

    void RefreshNow()
    {
        if (_handler is null || _refresh is null)
            return;

        _handler.RemoveCallbacks(_refresh);
        if (Looper.MyLooper() == Looper.MainLooper)
            Refresh();
        else
            _handler.Post(_refresh);
    }

    static ITrackingService? GetTracking() => IPlatformApplication.Current?.Services.GetService<ITrackingService>();

    static TimeSpan RefreshInterval =>
        IPlatformApplication.Current?.Services.GetService<TrackingOptions>()?.BackgroundNotificationInterval
        ?? DefaultRefreshInterval;

    void Refresh()
    {
        var tracking = GetTracking();
        if (tracking is null || tracking.State != TrackingState.Tracking)
        {
            // Safety net: the walk ended (or the app is gone) without the service being told to stop.
            StopSelf();
            return;
        }

        try
        {
            NotificationManager?.Notify(NotificationId, BuildNotification(tracking));
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not refresh the tracking notification: {ex}");
        }

        _handler?.PostDelayed(_refresh!, (long)RefreshInterval.TotalMilliseconds);
    }

    Notification BuildNotification(ITrackingService? tracking)
    {
        if (tracking is null)
            return BuildNotification(TrackingStatusFormatter.Format(TimeSpan.Zero, 0));

        var session = tracking.Session;
        var returnEstimate = tracking.IsReturnToStartActive ? session.EstimateReturn() : null;
        var contentText = TrackingStatusFormatter.FormatCompact(session.Elapsed, session.TotalMeters, returnEstimate);
        var expandedText = returnEstimate is not null
            ? TrackingStatusFormatter.Format(session.Elapsed, session.TotalMeters, returnEstimate)
            : null;

        return BuildNotification(contentText, expandedText);
    }

    NotificationManager? NotificationManager => GetSystemService(NotificationService) as NotificationManager;

    void EnsureNotificationChannel()
    {
        var channel = new NotificationChannel(ChannelId, "Walk tracking", NotificationImportance.Default)
        {
            Description = "Shows the time and distance of the walk being tracked.",
            LockscreenVisibility = NotificationVisibility.Public,
        };
        channel.SetSound(null, null);
        channel.EnableVibration(false);
        channel.EnableLights(false);
        channel.SetShowBadge(false);

        NotificationManager?.DeleteNotificationChannel(LegacyChannelId);
        NotificationManager?.CreateNotificationChannel(channel);
    }

    Notification BuildNotification(string contentText, string? expandedText = null)
    {
        var builder = new Notification.Builder(this, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_tracking)
            .SetContentTitle("Traxxer is tracking your walk")
            .SetContentText(contentText)
            .SetOngoing(true)
            .SetOnlyAlertOnce(true)
            .SetShowWhen(false)
            .SetCategory(Notification.CategoryService)
            .SetVisibility(NotificationVisibility.Public)
            .SetForegroundServiceBehavior((int)NotificationForegroundService.Immediate);

        if (expandedText is not null)
            builder.SetStyle(new Notification.BigTextStyle().BigText(expandedText));

        if (PackageName is { } packageName && PackageManager?.GetLaunchIntentForPackage(packageName) is { } launchIntent)
        {
            var contentIntent = PendingIntent.GetActivity(
                this, 0, launchIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            builder.SetContentIntent(contentIntent);
        }

        return builder.Build()!;
    }
}
