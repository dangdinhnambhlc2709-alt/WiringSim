using Avalonia.Threading;
using WiringSim.Simulation;

namespace WiringSim.Avalonia.Services;

/// <summary>
/// Triển khai <see cref="ISimulationTimer"/> cho Avalonia UI (Android / Desktop) bọc <see cref="DispatcherTimer"/> chu kỳ 50ms.
/// </summary>
public sealed class AvaloniaSimulationTimer : ISimulationTimer
{
    private readonly DispatcherTimer _dispatcherTimer;

    public TimeSpan Interval
    {
        get => _dispatcherTimer.Interval;
        set => _dispatcherTimer.Interval = value;
    }

    public event Action? Tick;

    public AvaloniaSimulationTimer(DispatcherPriority? priority = null)
    {
        _dispatcherTimer = new DispatcherTimer(priority ?? DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(CircuitSimulationEngine.TickIntervalMs)
        };
        _dispatcherTimer.Tick += (_, _) => Tick?.Invoke();
    }

    public void Start() => _dispatcherTimer.Start();

    public void Stop() => _dispatcherTimer.Stop();
}
