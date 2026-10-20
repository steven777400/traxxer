using Traxxer2.Core.Abstractions;

namespace Traxxer2.Services;

/// <summary>
/// <see cref="IUiTicker"/> backed by a MAUI <see cref="IDispatcherTimer"/>. The timer is created on first use,
/// from the UI thread, so the class can be constructed by the DI container at any time.
/// </summary>
public sealed class DispatcherUiTicker : IUiTicker
{
    IDispatcherTimer? _timer;

    public event EventHandler? Tick;

    public void Start(TimeSpan interval)
    {
        _timer ??= CreateTimer();
        _timer.Interval = interval;
        _timer.Start();
    }

    public void Stop() => _timer?.Stop();

    IDispatcherTimer CreateTimer()
    {
        var dispatcher = Dispatcher.GetForCurrentThread() ?? Application.Current?.Dispatcher
            ?? throw new InvalidOperationException("The UI ticker must be started from the UI thread.");

        var timer = dispatcher.CreateTimer();
        timer.Tick += (_, _) => Tick?.Invoke(this, EventArgs.Empty);
        return timer;
    }
}
