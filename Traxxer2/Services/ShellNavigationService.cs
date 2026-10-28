using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>Navigates with Shell routes, pushing the target on top of the current page. Does nothing if Shell is not available yet.</summary>
public sealed class ShellNavigationService : INavigationService
{
    public async Task NavigateToAsync(string route)
    {
        if (Shell.Current is not { } shell)
            return;

        await shell.GoToAsync(route);
    }
}
