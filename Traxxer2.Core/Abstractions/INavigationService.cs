namespace Traxxer2.Core.Abstractions;

public interface INavigationService
{
    /// <summary>Navigates to a route registered by the host, pushing the target page on top of the current one.</summary>
    Task NavigateToAsync(string route);
}
