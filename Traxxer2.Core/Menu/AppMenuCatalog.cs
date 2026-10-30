using Traxxer2.Core.Navigation;

namespace Traxxer2.Core.Menu;

/// <summary>
/// The entries shown in the hamburger menu, in display order. Add a new feature to the menu by appending an entry here
/// (and registering its route in the host); entries whose page does not exist yet point at the "coming soon" page.
/// </summary>
public static class AppMenuCatalog
{
    public static IReadOnlyList<AppMenuItem> Default { get; } =
    [
        new("history", "History", "history", AppRoutes.History),
        Placeholder("settings", "Settings", icon: "settings"),
        Placeholder("about", "About", icon: "info"),
    ];

    static AppMenuItem Placeholder(string id, string title, string icon) =>
        new(id, title, icon, AppRoutes.ComingSoonFor(title));
}
