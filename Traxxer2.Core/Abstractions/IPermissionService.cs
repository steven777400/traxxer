namespace Traxxer2.Core.Abstractions;

public interface IPermissionService
{
    /// <summary>Checks the location-when-in-use permission, prompting the user if needed. Returns true if granted.</summary>
    Task<bool> RequestLocationWhenInUseAsync();
}
