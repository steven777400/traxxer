using Traxxer2.Core.Abstractions;

namespace Traxxer2.Core.Tests.Fakes;

/// <summary>Manually driven <see cref="IUiTicker"/>: call <see cref="RaiseTick"/> to simulate a timer tick.</summary>
public sealed class FakeUiTicker : IUiTicker
{
    public event EventHandler? Tick;

    public bool IsRunning { get; private set; }

    public TimeSpan? Interval { get; private set; }

    public void Start(TimeSpan interval)
    {
        Interval = interval;
        IsRunning = true;
    }

    public void Stop() => IsRunning = false;

    /// <summary>Raises <see cref="Tick"/> only while running, like a real timer.</summary>
    public void RaiseTick()
    {
        if (IsRunning)
            Tick?.Invoke(this, EventArgs.Empty);
    }
}
