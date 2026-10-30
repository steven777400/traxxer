namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown to the user about the list of saved walks.</summary>
public static class HistoryMessages
{
    public static readonly UserMessage LoadFailed = new(
        "History unavailable",
        "Traxxer couldn't load your saved walks. Close the History page and open it again to retry.");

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
