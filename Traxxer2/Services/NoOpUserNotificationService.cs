using Traxxer2.Core.Abstractions;
using Traxxer2.Core.Messaging;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IUserNotificationService"/> for platforms without a notification adapter yet. It never shows
/// anything, so callers fall back to an in-app alert.
/// </summary>
public sealed class NoOpUserNotificationService : IUserNotificationService
{
    public bool TryNotify(UserMessage message, int notificationId) => false;
}
