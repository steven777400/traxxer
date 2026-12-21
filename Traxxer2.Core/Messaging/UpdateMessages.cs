namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown when a newer GitHub release of Traxxer is available.</summary>
public static class UpdateMessages
{
    public const string OpenReleasePageAction = "View release";
    public const string DismissAction = "Later";
    public const string AboutLinkText = "View release on GitHub";
    public const string AboutUpToDateText = "Up to date";

    public static string AboutFlagText(string releaseTag)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(releaseTag);
        return $"New version available ({releaseTag})";
    }

    public static UserMessage UpdateAvailable(string releaseTag, string currentVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(releaseTag);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentVersion);

        return new UserMessage(
            "Update available",
            $"A new version of Traxxer ({releaseTag}) is available. You currently have {currentVersion}. Open the GitHub release page to download it?");
    }
}
