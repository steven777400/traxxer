namespace Traxxer2.Core.Menu;

/// <summary>One entry in the hamburger menu.</summary>
/// <param name="Id">Stable identifier, unique within the menu.</param>
/// <param name="Title">Text shown to the user.</param>
/// <param name="Icon">Name of the image resource shown beside the title (e.g. <c>history</c>).</param>
/// <param name="Route">Route passed to <see cref="Abstractions.INavigationService"/> when the entry is selected.</param>
public sealed record AppMenuItem(string Id, string Title, string Icon, string Route);
