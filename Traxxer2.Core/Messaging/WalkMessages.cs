namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about recorded walks.</summary>
public static class WalkMessages
{
    public static readonly UserMessage SaveFailed = new(
        "Walk not saved",
        "Traxxer couldn't save your last walk to this device, so it won't appear in your history. Check that the device has free storage and try again on your next walk.");
}
