using Android.App;
using Android.Content;
using Android.Util;
using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IUserNotificationService"/> that posts a high-importance notification, so important events reach the
/// user even when the app UI is closed. It never prompts for permission (starting a walk already does); when
/// notifications are denied or disabled it reports that nothing was shown.
/// </summary>
public sealed class AndroidUserNotificationService : IUserNotificationService
{
    const string LogTag = "Traxxer2";
    const string ChannelId = "walk_alerts";

    public bool TryNotify(UserMessage message, int notificationId)
    {
        try
        {
            var context = Platform.AppContext;

            if (context.GetSystemService(Context.NotificationService) is not NotificationManager manager
                || !manager.AreNotificationsEnabled())
            {
                return false;
            }

            EnsureNotificationChannel(manager);
            manager.Notify(notificationId, BuildNotification(context, message));
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not post a notification: {ex}");
            return false;
        }
    }

    static void EnsureNotificationChannel(NotificationManager manager)
    {
        var channel = new NotificationChannel(ChannelId, "Walk alerts", NotificationImportance.High)
        {
            Description = "Tells you about important walk events, such as when a walk stops automatically or cannot be saved.",
            LockscreenVisibility = NotificationVisibility.Public,
        };

        manager.CreateNotificationChannel(channel);
    }

    static Notification BuildNotification(Context context, UserMessage message)
    {
        var firstLineEnd = message.Body.IndexOfAny(['\r', '\n']);
        var contentText = firstLineEnd >= 0 ? message.Body[..firstLineEnd] : message.Body;

        var builder = new Notification.Builder(context, ChannelId)
            .SetSmallIcon(Resource.Drawable.ic_stat_tracking)
            .SetContentTitle(message.Title)
            .SetContentText(contentText)
            .SetStyle(new Notification.BigTextStyle().BigText(message.Body))
            .SetAutoCancel(true)
            .SetCategory(Notification.CategoryStatus)
            .SetVisibility(NotificationVisibility.Public);

        if (context.PackageName is { } packageName
            && context.PackageManager?.GetLaunchIntentForPackage(packageName) is { } launchIntent)
        {
            var contentIntent = PendingIntent.GetActivity(
                context, 0, launchIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            builder.SetContentIntent(contentIntent);
        }

        return builder.Build()!;
    }
}
