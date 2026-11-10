using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.Menu;

/// <summary>
/// The action entries shown as icon buttons at the top of the hamburger drawer, in display order (the saved-walk history
/// list is shown below them and is not an entry). Add a new action by appending an entry here (and registering its route
/// in the host); entries whose page does not exist yet (settings, about) point at the "coming soon" page.
/// </summary>
public static class AppMenuCatalog
{
    public static IReadOnlyList<AppMenuItem> Default { get; } =
    [
        new AppMenuItem("calendar", "Calendar", "calendar", AppRoutes.Calendar),
        Placeholder("settings", "Settings", icon: "settings"),
        Placeholder("about", "About", icon: "info"),
    ];

    static AppMenuItem Placeholder(string id, string title, string icon) =>
        new(id, title, icon, AppRoutes.ComingSoonFor(title));
}
