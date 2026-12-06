namespace WiringSim.Models.Plc;

/// <summary>
/// Bộ lập lịch thời gian ảo xác định (Deterministic Virtual Clock) cho PLC S7-1200 (FEAT-001, Hợp đồng P1).
/// Quy tắc đồng hồ một điểm tăng (Single-Writer Clock):
/// - Chỉ duy nhất <see cref="AdvanceForScan(long)"/> (được gọi nội bộ đúng 1 lần bởi
///   <see cref="PlcRuntimeEngine.ExecuteScanCycle(PlcProgramModel, long)"/> trước Pha 1) được phép tăng <see cref="VirtualTimeMs"/>.
/// - Toàn bộ IEC Timer on-call và Clock Memory đọc trực tiếp từ <see cref="VirtualTimeMs"/>.
/// </summary>
public sealed class PlcScanScheduler
{
    public const long MaxSingleScanDeltaMs = 60_000;

    private double _fractionalRemainderMs;

    /// <summary>Thời gian ảo đơn điệu tích lũy tính bằng mili-giây (1 ms).</summary>
    public long VirtualTimeMs { get; private set; }

    /// <summary>Thời gian ảo tính bằng giây (suy xuất trực tiếp từ <see cref="VirtualTimeMs"/>).</summary>
    public double VirtualTimeSeconds => VirtualTimeMs / 1000.0;

    /// <summary>Tổng số vòng quét OB1 đã thực thi từ lần Reset gần nhất.</summary>
    public long ScanCount { get; private set; }

    /// <summary>Chu kỳ bước cố định (ms) dùng bởi <see cref="StepFixedCycles"/>. Mặc định 50 ms.</summary>
    public int FixedCycleMs { get; set; } = 50;

    /// <summary>Phần dư mili-giây chưa đủ 1 chu kỳ cố định (chỉ đọc, phục vụ chẩn đoán/kiểm thử).</summary>
    public double FractionalRemainderMs => _fractionalRemainderMs;

    public void Reset()
    {
        VirtualTimeMs = 0;
        ScanCount = 0;
        _fractionalRemainderMs = 0.0;
    }

    /// <summary>
    /// Điểm tăng DUY NHẤT của <see cref="VirtualTimeMs"/> và <see cref="ScanCount"/> trong toàn hệ thống (Hợp đồng P1).
    /// </summary>
    internal long AdvanceForScan(long deltaMs)
    {
        long clamped = deltaMs < 0 ? 0 : (deltaMs > MaxSingleScanDeltaMs ? MaxSingleScanDeltaMs : deltaMs);
        VirtualTimeMs += clamped;
        ScanCount++;
        return clamped;
    }

    /// <summary>
    /// Thực thi đúng 1 vòng quét PLC với bước thời gian ảo xác định <paramref name="deltaMs"/> (ms).
    /// Ủy quyền trực tiếp sang <see cref="PlcRuntimeEngine.ExecuteScanCycle(PlcProgramModel, long)"/>.
    /// </summary>
    public void ExecuteSingleScan(PlcRuntimeEngine runtime, PlcProgramModel program, long deltaMs)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(program);
        runtime.ExecuteScanCycle(program, deltaMs);
    }

    /// <summary>
    /// Tích lũy thời gian thực <paramref name="elapsedRealSeconds"/> (giây) vào phần dư và thực thi
    /// số nguyên lần các vòng quét cố định <see cref="FixedCycleMs"/> (Zero-GC).
    /// </summary>
    public int StepFixedCycles(PlcRuntimeEngine runtime, PlcProgramModel program, double elapsedRealSeconds)
    {
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(program);

        int stepMs = Math.Clamp(FixedCycleMs, 1, 6000);
        double addedMs = elapsedRealSeconds > 0.0 ? elapsedRealSeconds * 1000.0 : 0.0;
        double totalMs = _fractionalRemainderMs + addedMs;

        int executed = 0;
        while (totalMs + 1e-9 >= stepMs && !runtime.CpuStopRequested)
        {
            runtime.ExecuteScanCycle(program, (long)stepMs);
            totalMs -= stepMs;
            executed++;
        }

        _fractionalRemainderMs = totalMs > 1e-9 ? totalMs : 0.0;
        return executed;
    }
}
