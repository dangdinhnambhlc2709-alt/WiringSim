using System.Diagnostics;
using WiringSim.Core.Services;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Enums;

namespace WiringSim.Simulation;

/// <summary>
/// LỚP 3: SIMULATION ENGINE (v4.0 — Zero-GC Buffer Pooling)
/// - Duyệt đồ thị mạch điện 50ms BFS/DFS với bộ đệm tái sử dụng (không cấp phát mới Collection/LINQ/String trên đường nóng).
/// - Phát hiện ngắn mạch tổng quát &amp; bắt lỗi chuyên biệt khi đấu nhầm Đồng hồ Ampe song song vào nguồn!
/// - Giải bài toán dòng điện nhánh nối tiếp cho Đồng hồ Ampe (I1-I2) và Biến dòng đo lường CT (P1-P2 -> S1-S2 /5A).
/// - Kiểm tra quá áp cháy cuộn hút / cháy đèn / cháy cảm biến &amp; bảo vệ quá tải Rơ-le nhiệt.
/// </summary>
public sealed class CircuitSimulationEngine
{
    public const int TickIntervalMs = 50;
    public const double TickIntervalSeconds = TickIntervalMs / 1000.0;

    private readonly ISimulationTimer? _timer;
    private readonly Stopwatch _tickStopwatch = new();
    private IReadOnlyList<ElectricalComponent> _components = Array.Empty<ElectricalComponent>();
    private IReadOnlyList<WireModel> _wires = Array.Empty<WireModel>();

    private bool _unprotectedFaultLockout;

    // Bộ đệm tái sử dụng Zero-GC trên vòng lặp 50ms
    private readonly List<(Terminal Terminal, PotentialToken Token)> _allSources = new(32);
    private readonly List<(Terminal Terminal, PotentialToken Token)> _netSources = new(16);
    private readonly List<PotentialToken> _distinctTokens = new(16);
    private readonly Dictionary<Terminal, List<GraphEdge>> _adj = new(128);
    private readonly List<List<GraphEdge>> _edgeListPool = new(128);
    private int _edgeListPoolUsed;
    private readonly List<ConnectedNet> _nets = new(64);
    private readonly List<List<Terminal>> _netTerminalListPool = new(64);
    private int _netTerminalListPoolUsed;
    private readonly Queue<Terminal> _bfsQueue = new(128);
    private readonly HashSet<ElectricalComponent> _previouslyBurned = new(32);
    private readonly List<VfdComponent> _vfdBuffer = new(8);
    private readonly List<Motor3PhaseBaseComponent> _motorBuffer = new(16);
    private readonly List<ITwoWireSensorDevice> _activeTwoWire = new(8);
    private readonly Dictionary<int, List<PotentialToken>> _tokensByNet = new(32);
    private readonly List<List<PotentialToken>> _tokenListPool = new(32);
    private int _tokenListPoolUsed;
    private readonly Dictionary<Terminal, double> _dropMap = new(64);
    private readonly PriorityQueue<Terminal, double> _dijkstraPq = new(64);
    private readonly HashSet<Terminal> _sourceReachable = new(64);
    private readonly HashSet<Terminal> _loadSideTerminals = new(64);
    private readonly HashSet<Terminal> _sourceTerminals = new(32);
    private readonly HashSet<Terminal> _relaySideT = new(64);
    private readonly HashSet<Terminal> _relaySideL = new(64);
    private readonly HashSet<Terminal> _relayBlocked = new(8);
    private readonly Dictionary<int, HashSet<Terminal>> _activeLoadTerminalsByNet = new(32);
    private readonly List<HashSet<Terminal>> _terminalSetPool = new(32);
    private int _terminalSetPoolUsed;
    private readonly Dictionary<Terminal, int> _pruneDegree = new(64);
    private readonly HashSet<Terminal> _pruneRemoved = new(64);
    private readonly Queue<Terminal> _pruneQueue = new(64);
    private readonly Dictionary<Terminal, (Terminal From, GraphEdge Edge)> _parentMap = new(64);
    private readonly HashSet<Terminal> _visited = new(64);

    public bool IsRunning { get; private set; }
    public ShortCircuitFaultInfo? ActiveFault { get; private set; }

    public event Action? SimulationTickCompleted;
    public event Action<ShortCircuitFaultInfo>? ShortCircuitDetected;
    public event Action<string>? ComponentFaultAlert;

    private readonly record struct GraphEdge(
        Terminal To,
        WireModel? Wire,
        ElectricalComponent? InternalComponent,
        string Label);

    private readonly record struct ConnectedNet(int NetId, List<Terminal> Terminals);

    public CircuitSimulationEngine(ISimulationTimer? timer = null)
    {
        _timer = timer;
        if (_timer is not null)
        {
            _timer.Interval = TimeSpan.FromMilliseconds(TickIntervalMs);
            _timer.Tick += OnTimerTick;
        }
    }

    private void OnTimerTick()
    {
        // Đo deltaTime thực tế giữa hai vòng quét (kẹp an toàn 0.001s..0.25s tránh nhảy bước khi tạm dừng/breakpoint)
        double dt = _tickStopwatch.IsRunning
            ? Math.Clamp(_tickStopwatch.Elapsed.TotalSeconds, 0.001, 0.25)
            : TickIntervalSeconds;
        _tickStopwatch.Restart();
        StepSimulation(dt);
    }

    public void BindCircuit(IReadOnlyList<ElectricalComponent> components, IReadOnlyList<WireModel> wires)
    {
        _components = components;
        _wires = wires;
    }

    public void Start()
    {
        if (IsRunning) return;
        _unprotectedFaultLockout = false;
        ActiveFault = null;
        IsRunning = true;
        _tickStopwatch.Restart();
        StepSimulation(0.0);
        _timer?.Start();
    }

    public void Stop()
    {
        _timer?.Stop();
        _tickStopwatch.Reset();
        IsRunning = false;
        _unprotectedFaultLockout = false;
        ActiveFault = null;

        for (int i = 0; i < _wires.Count; i++)
            _wires[i].ResetSimulationState();

        for (int i = 0; i < _components.Count; i++)
            _components[i].ResetSimulationState();

        SimulationTickCompleted?.Invoke();
    }

    public void ClearFaultAlert()
    {
        ActiveFault = null;
        _unprotectedFaultLockout = false;
        SimulationTickCompleted?.Invoke();
    }

    public void StepSimulation(double deltaSeconds)
    {
        if (!IsRunning) return;

        int compCount = _components.Count;
        int wireCount = _wires.Count;

        for (int i = 0; i < compCount; i++)
        {
            var terms = _components[i].Terminals;
            for (int t = 0; t < terms.Count; t++)
                terms[t].ResetElectricalState();
        }

        for (int i = 0; i < wireCount; i++)
            _wires[i].ResetSimulationState();

        if (_unprotectedFaultLockout && ActiveFault is not null)
        {
            for (int i = 0; i < wireCount; i++)
            {
                var w = _wires[i];
                if (ActiveFault.FaultedWireIds.Contains(w.Id))
                    w.IsShortCircuitPath = true;
            }
            for (int i = 0; i < compCount; i++)
                _components[i].EvaluateSimulationStep(deltaSeconds, _wires);

            SimulationTickCompleted?.Invoke();
            return;
        }

        _allSources.Clear();
        _activeTwoWire.Clear();
        _vfdBuffer.Clear();
        _motorBuffer.Clear();
        _previouslyBurned.Clear();
        bool hasPlc = false;
        bool hasThermalRelay = false;
        bool hasFuse = false;
        bool hasCtOrAmmeter = false;

        for (int i = 0; i < compCount; i++)
        {
            var comp = _components[i];
            foreach (var src in comp.GetSourceOutputs())
                _allSources.Add(src);

            if (comp is ITwoWireSensorDevice { IsTwoWireActiveMode: true } tw)
                _activeTwoWire.Add(tw);
            if (comp is VfdComponent vfd)
                _vfdBuffer.Add(vfd);
            if (comp is Motor3PhaseBaseComponent m3)
                _motorBuffer.Add(m3);
            if (comp is PlcControllerComponent)
                hasPlc = true;
            if (comp is ThermalOverloadRelayComponent)
                hasThermalRelay = true;
            if (comp is FuseComponent)
                hasFuse = true;
            if (comp is CurrentTransformerComponent or AmmeterComponent)
                hasCtOrAmmeter = true;
            if (comp.IsBurnedOut)
                _previouslyBurned.Add(comp);
        }

        // Chỉ chạy tiền kiểm tra Cảm biến / Công tắc 2 dây khi mạch thực sự có thiết bị 2 dây đang bật chế độ 2 dây
        bool hasConductingTwoWire = false;
        if (_activeTwoWire.Count > 0)
        {
            EvaluateTwoWireSensorStates(_allSources);
            for (int i = 0; i < _activeTwoWire.Count; i++)
            {
                if (_activeTwoWire[i].IsConductingNow)
                {
                    hasConductingTwoWire = true;
                    break;
                }
            }
        }

        BuildConductiveGraph();
        FindConnectedNetsBfs();

        for (int nIdx = 0; nIdx < _nets.Count; nIdx++)
        {
            var net = _nets[nIdx];
            CollectSourcesForNet(net.NetId, excludePe: false);
            if (_netSources.Count >= 2 && TryFindConflict(_netSources, out var srcA, out var srcB, out string conflictReason))
            {
                HandleShortCircuit(_adj, net.Terminals, srcA, srcB, conflictReason);

                if (!_unprotectedFaultLockout)
                {
                    for (int i = 0; i < compCount; i++)
                    {
                        var terms = _components[i].Terminals;
                        for (int t = 0; t < terms.Count; t++)
                            terms[t].NetId = -1;
                    }

                    BuildConductiveGraph();
                    FindConnectedNetsBfs();
                    if (ActiveFault is not null)
                    {
                        for (int i = 0; i < wireCount; i++)
                        {
                            var w = _wires[i];
                            if (ActiveFault.FaultedWireIds.Contains(w.Id))
                                w.IsShortCircuitPath = true;
                        }
                    }
                }
                else
                {
                    SimulationTickCompleted?.Invoke();
                    return;
                }
                break;
            }
        }

        if (ActiveFault is not null)
        {
            for (int i = 0; i < wireCount; i++)
            {
                var w = _wires[i];
                if (ActiveFault.FaultedWireIds.Contains(w.Id))
                    w.IsShortCircuitPath = true;
            }
        }

        // Truyền thế điện áp cho mọi chân trong từng Net hợp lệ (chỉ chạy Dijkstra khi có cảm biến 2 dây đang dẫn!)
        for (int nIdx = 0; nIdx < _nets.Count; nIdx++)
        {
            var net = _nets[nIdx];
            CollectSourcesForNet(net.NetId, excludePe: false);
            if (_netSources.Count == 0) continue;

            _distinctTokens.Clear();
            bool isHotPotential = false;
            for (int i = 0; i < _netSources.Count; i++)
            {
                var tok = _netSources[i].Token;
                if (!_distinctTokens.Contains(tok))
                {
                    _distinctTokens.Add(tok);
                    if (IsHotPhase(tok)) isHotPotential = true;
                }
            }

            var primary = PickPrimaryDisplayToken(_distinctTokens);
            double baseDisplayVolts = termVoltageDisplay(primary, _distinctTokens, isHotPotential);

            bool useDropMap = false;
            if (hasConductingTwoWire)
            {
                ComputeTwoWireVoltageDrops(_netSources, primary.CurrentKind);
                useDropMap = true;
            }

            var terms = net.Terminals;
            for (int i = 0; i < terms.Count; i++)
            {
                var term = terms[i];
                double drop = useDropMap ? _dropMap.GetValueOrDefault(term, 0.0) : 0.0;
                if (drop > 0.001)
                {
                    for (int k = 0; k < _distinctTokens.Count; k++)
                        term.ActivePotentials.Add(_distinctTokens[k] with { SeriesVoltageDrop = _distinctTokens[k].SeriesVoltageDrop + drop });
                }
                else
                {
                    for (int k = 0; k < _distinctTokens.Count; k++)
                        term.ActivePotentials.Add(_distinctTokens[k]);
                }

                term.CurrentKind = primary.CurrentKind;
                term.Phase = primary.Phase;
                term.Voltage = isHotPotential
                    ? Math.Round(Math.Max(0.0, baseDisplayVolts - drop), 1)
                    : baseDisplayVolts;
                term.IsEnergized = isHotPotential;
            }
        }

        // Một lượt O(W) truyền thế điện áp & trạng thái mang điện lên toàn bộ dây dẫn
        for (int i = 0; i < wireCount; i++)
        {
            var wire = _wires[i];
            var termA = wire.TerminalA;
            if (termA.ActivePotentials.Count == 0) continue;
            var termB = wire.TerminalB;
            wire.CarriedPhase = termA.Phase;
            wire.IsEnergized = termA.IsEnergized;
            wire.CarriedVoltage = termA.IsEnergized
                ? Math.Min(termA.Voltage, termB.Voltage)
                : termA.Voltage;
        }

        // 1. Liên kết VFD cho PLC & đánh giá các tải tiêu thụ / điều khiển trước
        if (hasPlc)
        {
            for (int i = 0; i < compCount; i++)
            {
                if (_components[i] is PlcControllerComponent plc)
                    plc.Runtime.ModbusBus.ConnectedVfds = _vfdBuffer;
            }
        }

        for (int i = 0; i < compCount; i++)
        {
            var comp = _components[i];
            if (comp is AmmeterComponent or CurrentTransformerComponent or ThermalOverloadRelayComponent or FuseComponent)
                continue;

            comp.EvaluateSimulationStep(deltaSeconds, _wires);
            if (comp.IsBurnedOut && !_previouslyBurned.Contains(comp) && !string.IsNullOrWhiteSpace(comp.BurnoutReason))
            {
                ComponentFaultAlert?.Invoke(comp.BurnoutReason!);
            }
        }

        // 2. Cập nhật dòng tải đầu ra Biến tần (VFD), Rơ-le nhiệt & bảo vệ quá tải Cầu chì (RT18)
        if (_vfdBuffer.Count > 0)
            UpdateVfdOutputCurrents();

        if (hasThermalRelay)
        {
            UpdateThermalOverloadRelayCurrents();
            for (int i = 0; i < compCount; i++)
            {
                if (_components[i] is ThermalOverloadRelayComponent rn)
                    rn.EvaluateSimulationStep(deltaSeconds, _wires);
            }
        }

        if (hasFuse)
            EvaluateFuseOverloadProtection(deltaSeconds);

        // 3. Giải bài toán dòng điện nhánh nối tiếp cho Biến dòng CT (P1-P2) và Đồng hồ Ampe (I1-I2)
        if (hasCtOrAmmeter)
            SolveCurrentTransformersAndAmmeters(deltaSeconds);

        // 4. Đánh dấu hiệu ứng dòng điện chạy (Live Wire)
        MarkActiveCurrentFlowWires();

        SimulationTickCompleted?.Invoke();
    }

    private void CollectSourcesForNet(int netId, bool excludePe)
    {
        _netSources.Clear();
        for (int i = 0; i < _allSources.Count; i++)
        {
            var src = _allSources[i];
            if (src.Terminal.NetId == netId && (!excludePe || src.Token.Phase != PhaseType.PE))
                _netSources.Add(src);
        }
    }

    private static double termVoltageDisplay(PotentialToken primary, List<PotentialToken> tokens, bool isHot) =>
        primary.Voltage;

    private List<PotentialToken> RentTokenList()
    {
        if (_tokenListPoolUsed < _tokenListPool.Count)
        {
            var list = _tokenListPool[_tokenListPoolUsed++];
            list.Clear();
            return list;
        }
        var created = new List<PotentialToken>(4);
        _tokenListPool.Add(created);
        _tokenListPoolUsed++;
        return created;
    }

    /// <summary>
    /// Đánh giá trước điều kiện dẫn điện của các Cảm biến / Công tắc 2 dây:
    /// - Cảm biến 2 dây DC (10–30VDC): kiểm tra đúng phân cực (BN về phía +, BU về phía tải/-); nếu ngược cực thì không dẫn!
    /// - Cảm biến 2 dây AC (90–250VAC): chỉ dẫn với nguồn AC hợp lệ (trừ trường hợp đấu trực tiếp 2 đầu nguồn gây ngắn mạch).
    /// - Công tắc từ xi-lanh (SMC D-A93), Công tắc nhiệt (KSD301), Phao nước 2 dây: hỗ trợ AC/DC không phân cực.
    /// </summary>
    private void EvaluateTwoWireSensorStates(List<(Terminal Terminal, PotentialToken Token)> allSources)
    {
        if (_activeTwoWire.Count == 0) return;

        for (int i = 0; i < _activeTwoWire.Count; i++)
        {
            var dev = _activeTwoWire[i];
            dev.IsConductingNow = false;
            dev.IsReversePolarity = false;
        }

        BuildConductiveGraph();
        FindConnectedNetsBfs();

        _tokensByNet.Clear();
        _tokenListPoolUsed = 0;
        for (int i = 0; i < allSources.Count; i++)
        {
            var (term, tok) = allSources[i];
            if (term.NetId < 0) continue;
            if (!_tokensByNet.TryGetValue(term.NetId, out var list))
            {
                list = RentTokenList();
                _tokensByNet[term.NetId] = list;
            }
            list.Add(tok);
        }

        for (int i = 0; i < _activeTwoWire.Count; i++)
        {
            var dev = _activeTwoWire[i];
            if (dev.IsDamaged || !dev.WantsToConduct)
                continue;

            _tokensByNet.TryGetValue(dev.PinPositiveOrLine.NetId, out var tokensA);
            _tokensByNet.TryGetValue(dev.PinNegativeOrLoad.NetId, out var tokensB);

            bool aHasPlus = false, aHasMinus = false, aHasAc = false;
            double maxDcA = 0.0, maxAc = 0.0;
            if (tokensA is not null)
            {
                for (int k = 0; k < tokensA.Count; k++)
                {
                    var t = tokensA[k];
                    if (t.CurrentKind == CurrentKind.DC)
                    {
                        if (t.Phase == PhaseType.DC_Plus) aHasPlus = true;
                        else if (t.Phase == PhaseType.DC_Minus) aHasMinus = true;
                        if (t.Voltage > maxDcA) maxDcA = t.Voltage;
                    }
                    else if (t.CurrentKind == CurrentKind.AC)
                    {
                        aHasAc = true;
                        if (t.Voltage > maxAc) maxAc = t.Voltage;
                    }
                }
            }

            bool bHasPlus = false, bHasMinus = false, bHasAc = false;
            if (tokensB is not null)
            {
                for (int k = 0; k < tokensB.Count; k++)
                {
                    var t = tokensB[k];
                    if (t.CurrentKind == CurrentKind.DC)
                    {
                        if (t.Phase == PhaseType.DC_Plus) bHasPlus = true;
                        else if (t.Phase == PhaseType.DC_Minus) bHasMinus = true;
                    }
                    else if (t.CurrentKind == CurrentKind.AC)
                    {
                        bHasAc = true;
                        if (t.Voltage > maxAc) maxAc = t.Voltage;
                    }
                }
            }

            bool anyAc = aHasAc || bHasAc;
            bool anyDc = aHasPlus || aHasMinus || bHasPlus || bHasMinus;

            if (dev.RequiresDcPolarity)
            {
                if (bHasPlus || aHasMinus)
                {
                    dev.IsReversePolarity = true;
                    dev.IsConductingNow = false;
                    continue;
                }

                if (anyAc && !anyDc)
                {
                    dev.IsConductingNow = aHasAc && bHasAc;
                    continue;
                }

                if (aHasPlus && maxDcA < 9.5 && !bHasMinus)
                {
                    dev.IsConductingNow = false;
                    continue;
                }

                dev.IsConductingNow = true;
            }
            else if (!dev.AcceptsDc && dev.AcceptsAc)
            {
                if (anyDc && !anyAc)
                {
                    dev.IsConductingNow = (aHasPlus || aHasMinus) && (bHasPlus || bHasMinus);
                    continue;
                }

                if (anyAc && !(aHasAc && bHasAc) && maxAc > 0.1 && maxAc < 80.0)
                {
                    dev.IsConductingNow = false;
                    continue;
                }

                dev.IsConductingNow = true;
            }
            else
            {
                dev.IsConductingNow = true;
            }
        }

        // Xóa NetId tạm trước khi chạy FindConnectedNetsBfs chính thức
        for (int i = 0; i < _components.Count; i++)
        {
            var terms = _components[i].Terminals;
            for (int t = 0; t < terms.Count; t++)
                terms[t].NetId = -1;
        }
    }

    /// <summary>
    /// Tính sụt áp nhỏ nhất (Dijkstra) từ các chân nguồn tới mọi chân trong Net khi dòng đi qua Cảm biến 2 dây
    /// (2.5V cho DC và 3.5V cho AC). Sử dụng bộ đệm _dropMap &amp; _dijkstraPq tái sử dụng (0-alloc).
    /// </summary>
    private void ComputeTwoWireVoltageDrops(
        List<(Terminal Terminal, PotentialToken Token)> netSources,
        CurrentKind netKind)
    {
        _dropMap.Clear();
        _dijkstraPq.Clear();

        for (int i = 0; i < netSources.Count; i++)
        {
            var srcTerm = netSources[i].Terminal;
            if (_dropMap.TryAdd(srcTerm, 0.0))
                _dijkstraPq.Enqueue(srcTerm, 0.0);
        }

        while (_dijkstraPq.Count > 0)
        {
            _dijkstraPq.TryDequeue(out var u, out double dU);
            if (u is null || dU > _dropMap.GetValueOrDefault(u, double.MaxValue) + 1e-6)
                continue;

            if (!_adj.TryGetValue(u, out var edges)) continue;
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                double edgeDrop = 0.0;
                if (edge.InternalComponent is ITwoWireSensorDevice dev && dev.IsTwoWireActiveMode)
                    edgeDrop = netKind == CurrentKind.DC ? dev.VoltageDropDc : dev.VoltageDropAc;

                double nd = dU + edgeDrop;
                if (!_dropMap.TryGetValue(edge.To, out double curD) || nd < curD - 1e-6)
                {
                    _dropMap[edge.To] = nd;
                    _dijkstraPq.Enqueue(edge.To, nd);
                }
            }
        }
    }

    /// <summary>
    /// Tính toán dòng điện thực tế đi qua Biến dòng CT (P1-P2 -> quy đổi sang thứ cấp S1-S2 /5A)
    /// và Đồng hồ Ampe (I1-I2 trực tiếp hoặc qua mạch vòng thứ cấp CT).
    /// </summary>
    private void SolveCurrentTransformersAndAmmeters(double deltaSeconds)
    {
        int compCount = _components.Count;

        for (int i = 0; i < compCount; i++)
        {
            if (_components[i] is AmmeterComponent am)
            {
                am.RawInputAmps = 0;
                am.RawInputKind = CurrentKind.None;
            }
        }

        // A. Tính dòng sơ cấp P1-P2 và thứ cấp S1-S2 cho mọi Biến dòng CT
        for (int i = 0; i < compCount; i++)
        {
            if (_components[i] is not CurrentTransformerComponent ct) continue;

            var (amps, kind) = ComputeSeriesBranchCurrentThroughComponent(ct, ct.P1, ct.P2);
            if (kind == CurrentKind.AC && amps > 0.001)
            {
                ct.PrimaryCurrentAmps = Math.Round(amps, 2);
                var (primaryRated, _) = ct.GetRatioSpec();
                ct.SecondaryCurrentAmps = Math.Min(7.5, ct.PrimaryCurrentAmps * (5.0 / primaryRated));
            }
            else
            {
                ct.PrimaryCurrentAmps = 0;
                ct.SecondaryCurrentAmps = 0;
            }

            if (ct.SecondaryCurrentAmps > 0.001 && ct.S1.NetId >= 0 && ct.S1.NetId == ct.S2.NetId)
            {
                PropagateCtSecondaryLoop(ct);
            }
        }

        // B. Tính dòng trực tiếp cho các Đồng hồ Ampe đấu nối tiếp trên nhánh tải
        for (int i = 0; i < compCount; i++)
        {
            if (_components[i] is not AmmeterComponent am) continue;

            if (am.RawInputAmps <= 0.001)
            {
                var (amps, kind) = ComputeSeriesBranchCurrentThroughComponent(am, am.I1, am.I2);
                if (amps > 0.001)
                {
                    am.RawInputAmps = amps;
                    am.RawInputKind = kind;
                }
            }
            am.EvaluateSimulationStep(deltaSeconds, _wires);
        }
    }

    /// <summary>
    /// Tạm thời tách phần tử đo nối tiếp (Ampe kế I1-I2 hoặc CT P1-P2 hoặc Cầu chì) khỏi Net dẫn điện để xác định tập tải nằm phía sau phần tử đo.
    /// </summary>
    private (double Amps, CurrentKind Kind) ComputeSeriesBranchCurrentThroughComponent(
        ElectricalComponent seriesDevice,
        Terminal pinA,
        Terminal pinB)
    {
        int netId = pinA.NetId;
        if (netId < 0 || pinB.NetId != netId)
            return (0.0, CurrentKind.None);

        CollectSourcesForNet(netId, excludePe: true);
        if (_netSources.Count == 0)
            return (0.0, CurrentKind.None);

        _sourceReachable.Clear();
        _bfsQueue.Clear();
        for (int i = 0; i < _netSources.Count; i++)
        {
            var srcTerm = _netSources[i].Terminal;
            if (_sourceReachable.Add(srcTerm))
                _bfsQueue.Enqueue(srcTerm);
        }

        while (_bfsQueue.Count > 0)
        {
            var u = _bfsQueue.Dequeue();
            var edges = _adj[u];
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                if (edge.InternalComponent == seriesDevice) continue;
                if (_sourceReachable.Add(edge.To))
                    _bfsQueue.Enqueue(edge.To);
            }
        }

        bool aOnSource = _sourceReachable.Contains(pinA);
        bool bOnSource = _sourceReachable.Contains(pinB);
        if (aOnSource == bOnSource)
            return (0.0, CurrentKind.None);

        Terminal loadStartPin = aOnSource ? pinB : pinA;
        _loadSideTerminals.Clear();
        _loadSideTerminals.Add(loadStartPin);
        _bfsQueue.Enqueue(loadStartPin);
        while (_bfsQueue.Count > 0)
        {
            var u = _bfsQueue.Dequeue();
            var edges = _adj[u];
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                if (edge.InternalComponent == seriesDevice) continue;
                if (_loadSideTerminals.Add(edge.To))
                    _bfsQueue.Enqueue(edge.To);
            }
        }

        double totalAmps = 0.0;
        CurrentKind detectedKind = _netSources[0].Token.CurrentKind;

        // 1. Cộng dòng của Động cơ 3 pha có pha cấp qua nhánh này
        for (int i = 0; i < _motorBuffer.Count; i++)
        {
            var m3 = _motorBuffer[i];
            if (m3.OperatingCurrentAmps <= 0.01) continue;
            bool feedsMotor = false;
            var mTerms = m3.Terminals;
            for (int t = 0; t < mTerms.Count; t++)
            {
                var term = mTerms[t];
                if (term != m3.Pe && _loadSideTerminals.Contains(term))
                {
                    feedsMotor = true;
                    break;
                }
            }
            if (feedsMotor)
            {
                totalAmps += m3.OperatingCurrentAmps;
                detectedKind = CurrentKind.AC;
            }
        }

        // 2. Cộng dòng của tất cả các tải tiêu thụ khác
        for (int i = 0; i < _components.Count; i++)
        {
            var comp = _components[i];
            if (comp is Motor3PhaseBaseComponent) continue;
            foreach (var load in comp.GetActiveLoadPaths())
            {
                if (!load.IsActive) continue;
                bool aIn = _loadSideTerminals.Contains(load.TerminalA);
                bool bIn = _loadSideTerminals.Contains(load.TerminalB);
                if (aIn ^ bIn)
                {
                    totalAmps += load.CurrentAmps;
                    detectedKind = load.CurrentKind;
                }
            }
        }

        return (totalAmps, detectedKind);
    }

    private void PropagateCtSecondaryLoop(CurrentTransformerComponent ct)
    {
        _parentMap.Clear();
        _visited.Clear();
        _bfsQueue.Clear();
        _visited.Add(ct.S1);
        _bfsQueue.Enqueue(ct.S1);

        while (_bfsQueue.Count > 0)
        {
            var u = _bfsQueue.Dequeue();
            if (u == ct.S2) break;
            var edges = _adj[u];
            for (int i = 0; i < edges.Count; i++)
            {
                var e = edges[i];
                if (_visited.Add(e.To))
                {
                    _parentMap[e.To] = (u, e);
                    _bfsQueue.Enqueue(e.To);
                }
            }
        }

        var cur = ct.S2;
        while (cur != ct.S1 && _parentMap.TryGetValue(cur, out var step))
        {
            if (step.Edge.InternalComponent is AmmeterComponent am)
            {
                am.RawInputAmps += ct.SecondaryCurrentAmps;
                am.RawInputKind = CurrentKind.AC;
            }
            if (step.Edge.Wire is not null)
            {
                step.Edge.Wire.IsEnergized = true;
                step.Edge.Wire.HasCurrentFlow = true;
            }
            cur = step.From;
        }
    }

    private void EvaluateFuseOverloadProtection(double deltaSeconds)
    {
        for (int i = 0; i < _components.Count; i++)
        {
            if (_components[i] is not FuseComponent fuse || fuse.IsBlown) continue;

            var (amps, _) = ComputeSeriesBranchCurrentThroughComponent(fuse, fuse.In1, fuse.Out2);
            fuse.MeasuredCurrentAmps = Math.Round(amps, 2);

            bool wasBlown = fuse.IsBlown;
            fuse.EvaluateSimulationStep(deltaSeconds, _wires);
            if (!wasBlown && fuse.IsBlown && !string.IsNullOrWhiteSpace(fuse.BlownReason))
            {
                ComponentFaultAlert?.Invoke(fuse.BlownReason!);
            }
        }
    }

    private void UpdateVfdOutputCurrents()
    {
        for (int i = 0; i < _vfdBuffer.Count; i++)
        {
            var vfd = _vfdBuffer[i];
            if (!vfd.IsRunning)
            {
                vfd.OutputCurrentAmps = 0.0;
                continue;
            }

            int uNet = vfd.U_Out.NetId;
            int vNet = vfd.V_Out.NetId;
            int wNet = vfd.W_Out.NetId;
            double totalAmps = 0.0;
            for (int mIdx = 0; mIdx < _motorBuffer.Count; mIdx++)
            {
                var m = _motorBuffer[mIdx];
                if (m.OperatingCurrentAmps <= 0.01) continue;
                bool fedByVfd = false;
                var mTerms = m.Terminals;
                for (int t = 0; t < mTerms.Count; t++)
                {
                    var term = mTerms[t];
                    if (term != m.Pe && term.NetId >= 0 &&
                        (term.NetId == uNet || term.NetId == vNet || term.NetId == wNet))
                    {
                        fedByVfd = true;
                        break;
                    }
                }
                if (fedByVfd)
                    totalAmps += m.OperatingCurrentAmps;
            }

            vfd.OutputCurrentAmps = Math.Round(totalAmps > 0.01 ? totalAmps : 0.3, 1);
        }
    }

    private void CollectRelaySideBfs(
        HashSet<Terminal> targetSet,
        Terminal s0, Terminal s1, Terminal s2,
        Terminal b0, Terminal b1, Terminal b2)
    {
        targetSet.Clear();
        _relayBlocked.Clear();
        _relayBlocked.Add(b0);
        _relayBlocked.Add(b1);
        _relayBlocked.Add(b2);
        _bfsQueue.Clear();

        if (targetSet.Add(s0)) _bfsQueue.Enqueue(s0);
        if (targetSet.Add(s1)) _bfsQueue.Enqueue(s1);
        if (targetSet.Add(s2)) _bfsQueue.Enqueue(s2);

        while (_bfsQueue.Count > 0)
        {
            var cur = _bfsQueue.Dequeue();
            if (!_adj.TryGetValue(cur, out var edges)) continue;
            for (int i = 0; i < edges.Count; i++)
            {
                var to = edges[i].To;
                if (_relayBlocked.Contains(to)) continue;
                if (targetSet.Add(to)) _bfsQueue.Enqueue(to);
            }
        }
    }

    private void UpdateThermalOverloadRelayCurrents()
    {
        _sourceTerminals.Clear();
        for (int i = 0; i < _allSources.Count; i++)
            _sourceTerminals.Add(_allSources[i].Terminal);

        for (int i = 0; i < _components.Count; i++)
        {
            if (_components[i] is not ThermalOverloadRelayComponent relay) continue;

            CollectRelaySideBfs(_relaySideT, relay.T1Out, relay.T2Out, relay.T3Out, relay.L1In, relay.L2In, relay.L3In);

            bool tReachesSource = false;
            foreach (var t in _relaySideT)
            {
                if (_sourceTerminals.Contains(t)) { tReachesSource = true; break; }
            }

            HashSet<Terminal> loadSideNodes;
            if (!tReachesSource)
            {
                loadSideNodes = _relaySideT;
            }
            else
            {
                CollectRelaySideBfs(_relaySideL, relay.L1In, relay.L2In, relay.L3In, relay.T1Out, relay.T2Out, relay.T3Out);
                bool lReachesSource = false;
                foreach (var t in _relaySideL)
                {
                    if (_sourceTerminals.Contains(t)) { lReachesSource = true; break; }
                }
                loadSideNodes = lReachesSource ? _relaySideT : _relaySideL;
            }

            double branchCurrent = 0.0;
            for (int mIdx = 0; mIdx < _motorBuffer.Count; mIdx++)
            {
                var m = _motorBuffer[mIdx];
                if (m.OperatingCurrentAmps <= 0.01) continue;
                bool connectedOnLoadSide = false;
                var mTerms = m.Terminals;
                for (int t = 0; t < mTerms.Count; t++)
                {
                    var term = mTerms[t];
                    if (term != m.Pe && loadSideNodes.Contains(term))
                    {
                        connectedOnLoadSide = true;
                        break;
                    }
                }
                if (connectedOnLoadSide)
                    branchCurrent += m.OperatingCurrentAmps;
            }

            relay.MeasuredCurrentAmps = Math.Round(branchCurrent, 1);
        }
    }

    private List<GraphEdge> RentEdgeList()
    {
        if (_edgeListPoolUsed < _edgeListPool.Count)
        {
            var list = _edgeListPool[_edgeListPoolUsed++];
            list.Clear();
            return list;
        }
        var created = new List<GraphEdge>(4);
        _edgeListPool.Add(created);
        _edgeListPoolUsed++;
        return created;
    }

    private void BuildConductiveGraph()
    {
        _adj.Clear();
        _edgeListPoolUsed = 0;

        for (int i = 0; i < _components.Count; i++)
        {
            var terms = _components[i].Terminals;
            for (int t = 0; t < terms.Count; t++)
                _adj[terms[t]] = RentEdgeList();
        }

        // Không tạo chuỗi mô tả dây ở đường nóng 50ms (chỉ định dạng chuỗi trong HandleShortCircuit khi xảy ra sự cố)
        for (int i = 0; i < _wires.Count; i++)
        {
            var wire = _wires[i];
            if (!_adj.TryGetValue(wire.TerminalA, out var listA) || !_adj.TryGetValue(wire.TerminalB, out var listB))
                continue;

            listA.Add(new GraphEdge(wire.TerminalB, wire, null, string.Empty));
            listB.Add(new GraphEdge(wire.TerminalA, wire, null, string.Empty));
        }

        for (int i = 0; i < _components.Count; i++)
        {
            var comp = _components[i];
            foreach (var path in comp.GetInternalConductivePaths())
            {
                if (!_adj.TryGetValue(path.TerminalA, out var listA) || !_adj.TryGetValue(path.TerminalB, out var listB))
                    continue;

                listA.Add(new GraphEdge(path.TerminalB, null, comp, path.PathLabel));
                listB.Add(new GraphEdge(path.TerminalA, null, comp, path.PathLabel));
            }
        }
    }

    private List<Terminal> RentNetTerminalList()
    {
        if (_netTerminalListPoolUsed < _netTerminalListPool.Count)
        {
            var list = _netTerminalListPool[_netTerminalListPoolUsed++];
            list.Clear();
            return list;
        }
        var created = new List<Terminal>(8);
        _netTerminalListPool.Add(created);
        _netTerminalListPoolUsed++;
        return created;
    }

    private void FindConnectedNetsBfs()
    {
        _nets.Clear();
        _netTerminalListPoolUsed = 0;
        _bfsQueue.Clear();
        int nextNetId = 0;

        foreach (var startTerm in _adj.Keys)
        {
            if (startTerm.NetId >= 0) continue;

            int currentNetId = nextNetId++;
            var list = RentNetTerminalList();

            startTerm.NetId = currentNetId;
            _bfsQueue.Enqueue(startTerm);

            while (_bfsQueue.Count > 0)
            {
                var u = _bfsQueue.Dequeue();
                list.Add(u);

                var edges = _adj[u];
                for (int i = 0; i < edges.Count; i++)
                {
                    var to = edges[i].To;
                    if (to.NetId < 0)
                    {
                        to.NetId = currentNetId;
                        _bfsQueue.Enqueue(to);
                    }
                }
            }

            _nets.Add(new ConnectedNet(currentNetId, list));
        }
    }

    private static bool TryFindConflict(
        List<(Terminal Terminal, PotentialToken Token)> netSources,
        out (Terminal Terminal, PotentialToken Token) srcA,
        out (Terminal Terminal, PotentialToken Token) srcB,
        out string reason)
    {
        for (int i = 0; i < netSources.Count; i++)
        {
            for (int j = i + 1; j < netSources.Count; j++)
            {
                var a = netSources[i];
                var b = netSources[j];

                if (ArePotentialsShorting(a.Token, b.Token, out reason))
                {
                    srcA = a;
                    srcB = b;
                    return true;
                }
            }
        }

        srcA = default;
        srcB = default;
        reason = string.Empty;
        return false;
    }

    private static bool ArePotentialsShorting(PotentialToken a, PotentialToken b, out string reason)
    {
        reason = string.Empty;

        if (a.CurrentKind != b.CurrentKind && a.CurrentKind != CurrentKind.None && b.CurrentKind != CurrentKind.None)
        {
            reason = LocalizationManager.Format("Str.Fault.AcDcMix", a.CurrentKind, b.CurrentKind);
            return true;
        }

        if (a.CurrentKind == CurrentKind.AC && b.CurrentKind == CurrentKind.AC)
        {
            if (a.Phase == b.Phase && Math.Abs(a.Voltage - b.Voltage) < 2.0)
                return false;

            bool aIsLine = a.Phase is PhaseType.L1 or PhaseType.L2 or PhaseType.L3;
            bool bIsLine = b.Phase is PhaseType.L1 or PhaseType.L2 or PhaseType.L3;

            if (aIsLine && bIsLine)
            {
                reason = LocalizationManager.Format("Str.Fault.PhaseToPhase", a.Phase, b.Phase);
                return true;
            }

            if ((aIsLine && b.Phase == PhaseType.N) || (bIsLine && a.Phase == PhaseType.N))
            {
                var linePhase = aIsLine ? a.Phase : b.Phase;
                reason = LocalizationManager.Format("Str.Fault.PhaseToNeutral", linePhase);
                return true;
            }

            if ((aIsLine && b.Phase == PhaseType.PE) || (bIsLine && a.Phase == PhaseType.PE))
            {
                var linePhase = aIsLine ? a.Phase : b.Phase;
                reason = LocalizationManager.Format("Str.Fault.PhaseToEarth", linePhase);
                return true;
            }
        }

        if (a.CurrentKind == CurrentKind.DC && b.CurrentKind == CurrentKind.DC)
        {
            if ((a.Phase == PhaseType.DC_Plus && b.Phase == PhaseType.DC_Minus) ||
                (a.Phase == PhaseType.DC_Minus && b.Phase == PhaseType.DC_Plus))
            {
                reason = LocalizationManager.Get("Str.Fault.DcShort");
                return true;
            }

            if (a.Phase == PhaseType.DC_Plus && b.Phase == PhaseType.DC_Plus && Math.Abs(a.Voltage - b.Voltage) > 0.5)
            {
                reason = LocalizationManager.Format("Str.Fault.DcDiffVolt", a.Voltage, b.Voltage);
                return true;
            }
        }

        return false;
    }

    private void HandleShortCircuit(
        Dictionary<Terminal, List<GraphEdge>> adj,
        List<Terminal> netTerminals,
        (Terminal Terminal, PotentialToken Token) srcA,
        (Terminal Terminal, PotentialToken Token) srcB,
        string reason)
    {
        _parentMap.Clear();
        _visited.Clear();
        _bfsQueue.Clear();
        _visited.Add(srcA.Terminal);
        _bfsQueue.Enqueue(srcA.Terminal);

        while (_bfsQueue.Count > 0)
        {
            var u = _bfsQueue.Dequeue();
            if (u == srcB.Terminal) break;

            var edges = adj[u];
            for (int i = 0; i < edges.Count; i++)
            {
                var edge = edges[i];
                if (_visited.Add(edge.To))
                {
                    _parentMap[edge.To] = (u, edge);
                    _bfsQueue.Enqueue(edge.To);
                }
            }
        }

        var pathEdges = new List<(Terminal From, Terminal To, GraphEdge Edge)>();
        var cur = srcB.Terminal;
        while (cur != srcA.Terminal && _parentMap.TryGetValue(cur, out var step))
        {
            pathEdges.Add((step.From, cur, step.Edge));
            cur = step.From;
        }
        pathEdges.Reverse();

        var faultedWireIds = new HashSet<string>();
        var breakersToTrip = new HashSet<ICircuitBreaker>();
        var fusesToBlow = new HashSet<FuseComponent>();
        AmmeterComponent? shortedAmmeter = null;
        ITwoWireSensorDevice? shortedTwoWire = null;

        for (int i = 0; i < pathEdges.Count; i++)
        {
            var step = pathEdges[i];
            if (step.Edge.Wire is not null)
            {
                step.Edge.Wire.IsShortCircuitPath = true;
                faultedWireIds.Add(step.Edge.Wire.Id);
            }
            if (step.Edge.InternalComponent is ICircuitBreaker cb && cb.IsOn)
                breakersToTrip.Add(cb);
            if (step.Edge.InternalComponent is FuseComponent fuse && !fuse.IsBlown)
                fusesToBlow.Add(fuse);
            if (step.Edge.InternalComponent is AmmeterComponent am)
                shortedAmmeter = am;
            if (step.Edge.InternalComponent is ITwoWireSensorDevice tw && tw.IsTwoWireActiveMode)
                shortedTwoWire = tw;
        }

        if (breakersToTrip.Count == 0 && fusesToBlow.Count == 0)
        {
            for (int i = 0; i < netTerminals.Count; i++)
            {
                var term = netTerminals[i];
                if (term.Owner is ICircuitBreaker cb && cb.IsOn)
                    breakersToTrip.Add(cb);
                else if (term.Owner is FuseComponent fuse && !fuse.IsBlown)
                    fusesToBlow.Add(fuse);
            }
        }

        if (shortedTwoWire is not null)
            shortedTwoWire.DamageByNoLoadShort(LocalizationManager.Get("Str.Fault.TwoWireNoLoadShort"));

        PlcControllerComponent? faultedPlc = null;
        if (srcA.Terminal.Owner is PlcControllerComponent plcA && srcA.Terminal.Id.StartsWith('Q'))
            faultedPlc = plcA;
        else if (srcB.Terminal.Owner is PlcControllerComponent plcB && srcB.Terminal.Id.StartsWith('Q'))
            faultedPlc = plcB;

        if (faultedPlc is not null)
            faultedPlc.TriggerOutputShortFault(LocalizationManager.Format("Str.Plc.OutputShortFault", faultedPlc.DisplayName));

        var trippedNames = new List<string>();
        var blownFuseNames = new List<string>();
        foreach (var fuse in fusesToBlow)
        {
            fuse.Blow(reason);
            blownFuseNames.Add(fuse.DisplayName);
        }
        foreach (var cb in breakersToTrip)
        {
            cb.TripShortCircuit();
            if (cb is ElectricalComponent comp)
                trippedNames.Add(comp.DisplayName);
        }

        SimPoint faultPoint;
        if (shortedTwoWire is ElectricalComponent twComp)
        {
            faultPoint = new SimPoint(twComp.X + twComp.Width / 2.0, twComp.Y + twComp.Height / 2.0);
        }
        else if (shortedAmmeter is not null)
        {
            faultPoint = new SimPoint(shortedAmmeter.X + shortedAmmeter.Width / 2.0, shortedAmmeter.Y + shortedAmmeter.Height / 2.0);
        }
        else
        {
            faultPoint = new SimPoint(
                (srcA.Terminal.CanvasX + srcB.Terminal.CanvasX) / 2.0,
                (srcA.Terminal.CanvasY + srcB.Terminal.CanvasY) / 2.0);
        }

        string locationDesc = $"{srcA.Terminal.Owner.DisplayName}:{srcA.Terminal.Name} ↔ {srcB.Terminal.Owner.DisplayName}:{srcB.Terminal.Name}";

        var wireSteps = new List<(Terminal From, Terminal To, GraphEdge Edge)>();
        for (int i = 0; i < pathEdges.Count; i++)
        {
            if (pathEdges[i].Edge.Wire is not null)
                wireSteps.Add(pathEdges[i]);
        }

        if (wireSteps.Count > 0)
        {
            var focalStep = wireSteps[wireSteps.Count / 2];
            var w = focalStep.Edge.Wire!;
            if (shortedAmmeter is null && shortedTwoWire is null)
            {
                if (w.RoutedPoints.Count >= 2)
                {
                    int midIdx = w.RoutedPoints.Count / 2;
                    SimPoint p1 = w.RoutedPoints[midIdx - 1];
                    SimPoint p2 = w.RoutedPoints[midIdx];
                    faultPoint = new SimPoint((p1.X + p2.X) / 2.0, (p1.Y + p2.Y) / 2.0);
                }
                else
                {
                    faultPoint = new SimPoint(
                        (focalStep.From.CanvasX + focalStep.To.CanvasX) / 2.0,
                        (focalStep.From.CanvasY + focalStep.To.CanvasY) / 2.0);
                }
            }

            locationDesc = LocalizationManager.Format(
                "Str.Fault.LocationWire",
                focalStep.From.Owner.DisplayName,
                focalStep.From.Name,
                focalStep.To.Owner.DisplayName,
                focalStep.To.Name,
                faultPoint.X,
                faultPoint.Y);
        }

        _unprotectedFaultLockout = trippedNames.Count == 0 && blownFuseNames.Count == 0 && shortedTwoWire is null && faultedPlc is null;

        string headerTitle = shortedTwoWire is not null
            ? LocalizationManager.Get("Str.Fault.TwoWireNoLoadShort")
            : (shortedAmmeter is not null
                ? LocalizationManager.Get("Str.Fault.AmmeterParallelShort")
                : LocalizationManager.Get("Str.Fault.ShortHeader"));

        string actionText;
        if (blownFuseNames.Count > 0 && trippedNames.Count > 0)
            actionText = $"{LocalizationManager.Format("Str.Fault.FuseBlownShort", string.Join(", ", blownFuseNames))} {LocalizationManager.Format("Str.Fault.TrippedMcb", string.Join(", ", trippedNames))}";
        else if (blownFuseNames.Count > 0)
            actionText = LocalizationManager.Format("Str.Fault.FuseBlownShort", string.Join(", ", blownFuseNames));
        else if (trippedNames.Count > 0)
            actionText = LocalizationManager.Format("Str.Fault.TrippedMcb", string.Join(", ", trippedNames));
        else
            actionText = LocalizationManager.Get("Str.Fault.NoMcbLockout");

        ActiveFault = new ShortCircuitFaultInfo
        {
            Title = headerTitle,
            DetailMessage = $"{reason}. {actionText}",
            LocationDescription = locationDesc,
            FaultCanvasPoint = faultPoint,
            FaultedWireIds = faultedWireIds,
            TrippedBreakerNames = trippedNames
        };

        ShortCircuitDetected?.Invoke(ActiveFault);
    }

    private HashSet<Terminal> RentTerminalSet()
    {
        if (_terminalSetPoolUsed < _terminalSetPool.Count)
        {
            var set = _terminalSetPool[_terminalSetPoolUsed++];
            set.Clear();
            return set;
        }
        var created = new HashSet<Terminal>();
        _terminalSetPool.Add(created);
        _terminalSetPoolUsed++;
        return created;
    }

    private void MarkActiveCurrentFlowWires()
    {
        _activeLoadTerminalsByNet.Clear();
        _terminalSetPoolUsed = 0;

        for (int i = 0; i < _components.Count; i++)
        {
            foreach (var load in _components[i].GetActiveLoadPaths())
            {
                if (!load.IsActive) continue;
                AddNetEndpoint(load.TerminalA);
                AddNetEndpoint(load.TerminalB);
            }
        }

        if (_activeLoadTerminalsByNet.Count == 0)
            return;

        for (int nIdx = 0; nIdx < _nets.Count; nIdx++)
        {
            var net = _nets[nIdx];
            if (!_activeLoadTerminalsByNet.TryGetValue(net.NetId, out var requiredEndpoints) || requiredEndpoints.Count == 0)
                continue;

            for (int i = 0; i < _allSources.Count; i++)
            {
                var src = _allSources[i];
                if (src.Terminal.NetId == net.NetId && src.Token.Phase != PhaseType.PE)
                    requiredEndpoints.Add(src.Terminal);
            }

            if (requiredEndpoints.Count < 2)
                continue;

            _pruneDegree.Clear();
            _pruneRemoved.Clear();
            _pruneQueue.Clear();

            var terms = net.Terminals;
            for (int i = 0; i < terms.Count; i++)
            {
                var t = terms[i];
                int deg = _adj[t].Count;
                _pruneDegree[t] = deg;
                if (deg <= 1 && !requiredEndpoints.Contains(t))
                    _pruneQueue.Enqueue(t);
            }

            while (_pruneQueue.Count > 0)
            {
                var leaf = _pruneQueue.Dequeue();
                if (!_pruneRemoved.Add(leaf)) continue;

                var edges = _adj[leaf];
                for (int i = 0; i < edges.Count; i++)
                {
                    var to = edges[i].To;
                    if (_pruneRemoved.Contains(to)) continue;
                    int newDeg = _pruneDegree[to] - 1;
                    _pruneDegree[to] = newDeg;
                    if (newDeg <= 1 && !requiredEndpoints.Contains(to))
                        _pruneQueue.Enqueue(to);
                }
            }

            for (int i = 0; i < terms.Count; i++)
            {
                var t = terms[i];
                if (_pruneRemoved.Contains(t)) continue;
                t.HasCurrentFlow = true;

                var edges = _adj[t];
                for (int e = 0; e < edges.Count; e++)
                {
                    var edge = edges[e];
                    if (!_pruneRemoved.Contains(edge.To) && edge.Wire is not null)
                        edge.Wire.HasCurrentFlow = true;
                }
            }
        }
    }

    private void AddNetEndpoint(Terminal t)
    {
        if (t.NetId < 0) return;
        if (!_activeLoadTerminalsByNet.TryGetValue(t.NetId, out var set))
        {
            set = RentTerminalSet();
            _activeLoadTerminalsByNet[t.NetId] = set;
        }
        set.Add(t);
    }

    private static bool IsHotPhase(PotentialToken token) =>
        token.Phase is PhaseType.L1 or PhaseType.L2 or PhaseType.L3 or PhaseType.DC_Plus;

    private static PotentialToken PickPrimaryDisplayToken(List<PotentialToken> tokens)
    {
        for (int i = 0; i < tokens.Count; i++)
        {
            if (IsHotPhase(tokens[i]))
                return tokens[i];
        }
        return tokens[0];
    }
}
