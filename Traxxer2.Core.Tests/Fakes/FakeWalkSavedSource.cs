using Traxxer2.Core.Persistence;
using Traxxer2.Core.Tracking;

namespace Traxxer2.Core.Tests.Fakes;

public sealed class FakeWalkSavedSource : IWalkSavedSource
{
    public event EventHandler<WalkSummary>? WalkSaved;

    public bool HasSubscribers => WalkSaved is not null;

    public void Raise(WalkSummary walk) => WalkSaved?.Invoke(this, walk);
}
