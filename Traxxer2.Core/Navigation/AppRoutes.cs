namespace Traxxer2.Core.Navigation;

/// <summary>Route names understood by <see cref="Abstractions.INavigationService"/>. Add a constant here for each new page.</summary>
public static class AppRoutes
{
    /// <summary>Goes back one page, to whatever the current page was opened from.</summary>
    public const string Back = "..";

    /// <summary>The list of saved walks.</summary>
    public const string History = "history";

    /// <summary>Shared placeholder page for menu entries whose feature is not built yet.</summary>
    public const string ComingSoon = "coming-soon";

    /// <summary>Builds the placeholder route, passing the feature name as the <c>title</c> query parameter.</summary>
    public static string ComingSoonFor(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        return $"{ComingSoon}?title={Uri.EscapeDataString(title)}";
    }
}
