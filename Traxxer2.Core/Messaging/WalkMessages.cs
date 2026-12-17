using Traxxer2.Core.Formatting;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about recorded walks.</summary>
public static class WalkMessages
{
    public static readonly UserMessage SaveFailed = new(
        "Walk not saved",
        "Traxxer couldn't save your last walk to this device, so it won't appear in your history. Check that the device has free storage and try again on your next walk.");

    /// <summary>
    /// Formats the notice shown when a walk stops automatically upon returning to the start, putting the walk's total
    /// time and distance on the first line so they stay visible when the notification is collapsed.
    /// </summary>
    public static UserMessage AutoStopped(
        WalkSummary walk,
        DistanceUnit unit = TrackingStatusFormatter.DisplayUnit,
        IFormatProvider? provider = null)
    {
        ArgumentNullException.ThrowIfNull(walk);

        var summary = TrackingStatusFormatter.Format(walk.Duration, walk.DistanceMeters, unit, provider);
        return new UserMessage(
            "Walk stopped",
            $"{summary}\nYou returned to the start, so Traxxer stopped tracking your walk. You can resume it if you want to continue.");
    }
}
