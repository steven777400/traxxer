using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

public sealed class MauiPermissionService : IPermissionService
{
    public async Task<bool> RequestLocationWhenInUseAsync()
    {
        var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
        if (status != PermissionStatus.Granted)
            status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();

        return status == PermissionStatus.Granted;
    }

    /// <summary>Only Android 13+ requires a runtime permission to show the tracking notification.</summary>
    public Task<bool> RequestNotificationsAsync() =>
#if ANDROID
        RequestPostNotificationsAsync();

    static async Task<bool> RequestPostNotificationsAsync()
    {
        var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
        if (status != PermissionStatus.Granted)
            status = await Permissions.RequestAsync<Permissions.PostNotifications>();

        return status == PermissionStatus.Granted;
    }
#else
        Task.FromResult(true);
#endif
}
