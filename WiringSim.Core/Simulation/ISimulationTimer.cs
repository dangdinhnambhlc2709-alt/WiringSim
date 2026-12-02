namespace WiringSim.Simulation;

/// <summary>
/// Giao diện bộ định thời độc lập nền tảng dùng cho vòng lặp mô phỏng mạch điện.
/// </summary>
public interface ISimulationTimer
{
    TimeSpan Interval { get; set; }
    event Action? Tick;
    void Start();
    void Stop();
}
