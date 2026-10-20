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
}
