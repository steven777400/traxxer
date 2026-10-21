using Traxxer2.Core.Messaging;

namespace Traxxer2.Core.Abstractions;

/// <summary>
/// Posts a user-visible system notification, for events the user must hear about even when the app UI is closed
/// (e.g. a walk that could not be saved). Implementations own all platform specifics and must never throw.
/// </summary>
public interface IUserNotificationService
{
    /// <summary>
    /// Shows <paramref name="message"/> as a notification. Returns false if nothing was shown (notifications are
    /// disabled, denied or unsupported on this platform), so the caller can fall back to another channel.
    /// </summary>
    /// <param name="message">What to show.</param>
    /// <param name="notificationId">
    /// Identifies the notification: posting again with the same id replaces it, a different id adds another one.
    /// </param>
    bool TryNotify(UserMessage message, int notificationId);
}
