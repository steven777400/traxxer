namespace Traxxer2.Core.Navigation;

/// <summary>Route names understood by <see cref="Abstractions.INavigationService"/>. Add a constant here for each new page.</summary>
public static class AppRoutes
{
    /// <summary>Goes back one page, to whatever the current page was opened from.</summary>
    public const string Back = "..";

    /// <summary>Shared placeholder page
    public const string ComingSoon = "coming-soon";

    /// <summary>The full-page walk calendar; a day tapped there reopens the menu on that day's walks.</summary>
    public const string Calendar = "calendar";

    /// <summary>The About page describing the app, its version, and project links.</summary>
    public const string About = "about";

    /// <summary>Builds the placeholder route, passing the feature name as the <c>title</c> query parameter.</summary>
    public static string ComingSoonFor(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);

        return $"{ComingSoon}?title={Uri.EscapeDataString(title)}";
    }
}
