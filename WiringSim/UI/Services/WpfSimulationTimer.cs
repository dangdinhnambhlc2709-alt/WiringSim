using System.Windows.Threading;
using WiringSim.Simulation;

namespace WiringSim.UI.Services;

/// <summary>
/// Adapter triển khai <see cref="ISimulationTimer"/> trên nền tảng Windows WPF bọc <see cref="DispatcherTimer"/>.
/// </summary>
public sealed class WpfSimulationTimer : ISimulationTimer
{
    private readonly DispatcherTimer _dispatcherTimer;

    public TimeSpan Interval
    {
        get => _dispatcherTimer.Interval;
        set => _dispatcherTimer.Interval = value;
    }

    public event Action? Tick;

    public WpfSimulationTimer(DispatcherPriority priority = DispatcherPriority.Render)
    {
        _dispatcherTimer = new DispatcherTimer(priority);
        _dispatcherTimer.Tick += (_, _) => Tick?.Invoke();
    }

    public void Start() => _dispatcherTimer.Start();

    public void Stop() => _dispatcherTimer.Stop();
}
