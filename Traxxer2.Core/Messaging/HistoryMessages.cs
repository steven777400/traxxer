namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about the list of saved walks.</summary>
public static class HistoryMessages
{
    public static readonly UserMessage LoadFailed = new(
        "History unavailable",
        "Traxxer couldn't load your saved walks. Close the History page and open it again to retry.");

    public static readonly UserMessage WalkInProgress = new(
        "Walk in progress",
        "Stop recording your current walk before opening a saved one.");

    public static readonly UserMessage WalkUnavailable = new(
        "Walk unavailable",
        "Traxxer couldn't open this walk. It may be damaged or no longer saved.");

    public static readonly UserMessage NameRequired = new(
        "Name required",
        "Enter a name before saving the walk.");

    public static readonly UserMessage RenameFailed = new(
        "Walk not renamed",
        "Traxxer couldn't save the new name. Please try again.");

    /// <summary>Tells the user how many saved walks were left out of the list because they could not be read.</summary>
    public static UserMessage UnreadableWalks(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);

        var subject = count == 1 ? "1 saved walk" : $"{count} saved walks";
        var verb = count == 1 ? "it" : "they";

        return new UserMessage(
            "Some walks can't be shown",
            $"Traxxer couldn't read {subject}, so {verb} won't appear in your history.");
    }
}
