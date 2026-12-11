namespace Traxxer2.Core.Messaging;

/// <summary>Strings shown on the About page and when opening its links fails.</summary>
public static class AboutMessages
{
    public const string Description =
        "Traxxer is an Android walk tracker that records your route using GPS—even with the screen off—and displays elapsed time, distance, speed, elevation, stops, and the shortest way back to the start on a map. Finished walks are saved locally and can be browsed, resumed, or exported as GPX or images.";

    public const string AiGeneratedNotice =
        "This app is AI generated. Its code, interface, and tests were created with AI assistance.";

    public const string GitHubUrl = "https://github.com/steven777400/traxxer";

    public const string PrivacyPolicyUrl = "https://github.com/steven777400/traxxer/blob/main/PlayStore/privacy.md";

    public const string ContactEmail = "traxxer@kolls.net";

    public const string Attribution = "Map data © OpenStreetMap contributors";

    public static UserMessage LinkOpenFailed(string target)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(target);

        return new UserMessage(
            "Couldn't open link",
            $"Traxxer couldn't open {target}.");
    }
}
