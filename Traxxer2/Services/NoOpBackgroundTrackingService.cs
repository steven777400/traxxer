using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IBackgroundTrackingService"/> for platforms that need no special handling to keep tracking while
/// backgrounded (or where it is not supported yet).
/// </summary>
public sealed class NoOpBackgroundTrackingService : IBackgroundTrackingService
{
    public void Start()
    {
    }

    public void Refresh()
    {
    }

    public void Stop()
    {
    }

    public void StopAfter(TimeSpan delay)
    {
    }
}
