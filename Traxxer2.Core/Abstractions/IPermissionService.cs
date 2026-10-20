namespace Traxxer2.Core.Abstractions;

public interface IPermissionService
{
    /// <summary>Checks the location-when-in-use permission, prompting the user if needed. Returns true if granted.</summary>
    Task<bool> RequestLocationWhenInUseAsync();

    /// <summary>
    /// Checks the permission to post notifications (required on Android 13+ to show the background-tracking
    /// notification), prompting the user if needed. Returns true if granted or not required on this platform.
    /// </summary>
    Task<bool> RequestNotificationsAsync();
}
