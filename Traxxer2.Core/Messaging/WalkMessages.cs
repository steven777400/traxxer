namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about recorded walks.</summary>
public static class WalkMessages
{
    public static readonly UserMessage SaveFailed = new(
        "Walk not saved",
        "Traxxer couldn't save your last walk to this device, so it won't appear in your history. Check that the device has free storage and try again on your next walk.");

    public static readonly UserMessage AutoStopped = new(
        "Walk stopped",
        "You returned to the start, so Traxxer stopped tracking your walk. You can resume it if you want to continue.");
}
