namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about the ongoing background-tracking notification.</summary>
public static class NotificationMessages
{
    public static readonly UserMessage PermissionDenied = new(
        "Notifications are off",
        "Traxxer can't show your walk's time and distance in the notification shade because notification permission was denied. Your walk will still be tracked in the background. You can enable notifications in the app's system settings.");
}
