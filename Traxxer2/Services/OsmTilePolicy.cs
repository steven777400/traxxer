namespace Traxxer2.Services;

static class OsmTilePolicy
{
    public static string UserAgent => $"Traxxer2/{AppInfo.Current.VersionString} (contact: traxxer@kolls.net)";
}
