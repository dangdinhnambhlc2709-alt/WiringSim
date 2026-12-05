using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Bộ thực thi đồ thị có hướng (DAG Topological Runtime) chuẩn Siemens TIA Portal cho PlcRuntimeEngine:
/// - Thực thi từng Network qua kế hoạch đã biên dịch sẵn (CompiledNetwork): mảng phẳng bool[] slot, 0-alloc trên vòng quét ổn định.
/// - Hỗ trợ cờ CollectLiveOverlay để tắt hoàn toàn ghi Dictionary &amp; nội suy chuỗi trạng thái khi chạy nền tốc độ cao.
/// - Chuẩn hóa thuật toán quét vòng lặp cho RS, SR, TON/TOF/TP/TONR, CTU/CTD/CTUD, Math, MOVE và So sánh (EN/ENO).
/// </summary>
public sealed partial class PlcRuntimeEngine
{
    /// <summary>
    /// Bật/tắt thu thập trạng thái Online Overlay (LiveNodePowerIn, LiveNodePowerOut, LiveNodeStatusText, LivePinStates, LiveConnectionStates).
    /// Đặt false khi chạy mô phỏng nền tốc độ cao để đạt Zero-GC (không tạo chuỗi trạng thái). Mặc định true.
    /// </summary>
    public bool CollectLiveOverlay { get; set; } = true;

    /// <summary>Trạng thái RLO trực tiếp của từng chân Pin (key = "NodeId:PinName").</summary>
    public Dictionary<string, bool> LivePinStates { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Trạng thái dòng điện logic của từng dây nối LadderConnection (key = Connection.Id).</summary>
    public Dictionary<string, bool> LiveConnectionStates { get; } = new(StringComparer.OrdinalIgnoreCase);

    public static string MakePinKey(string nodeId, string pinName) => $"{nodeId}:{pinName}";

    public bool GetLivePinState(string nodeId, string pinName) =>
        LivePinStates.TryGetValue(MakePinKey(nodeId, pinName), out bool val) && val;

    private bool EvalCompiledBoolPin(CompiledNetwork compiled, CompiledNode cn, int pinIdx)
    {
        if (pinIdx < 0) return false;

        var pin = cn.BoolInputs[pinIdx];
        bool result = false;
        int[] srcSlots = pin.SourceSlots;
        bool collect = CollectLiveOverlay;

        if (srcSlots.Length > 0)
        {
            bool[] signals = compiled.PinSignals;
            if (collect)
            {
                string[] connIds = pin.ConnectionIds;
                for (int i = 0; i < srcSlots.Length; i++)
                {
                    bool sig = signals[srcSlots[i]];
                    LiveConnectionStates[connIds[i]] = sig;
                    if (sig) result = true;
                }
            }
            else
            {
                for (int i = 0; i < srcSlots.Length; i++)
                {
                    if (signals[srcSlots[i]])
                    {
                        result = true;
                        break;
                    }
                }
            }

            if (cn.Node.Pins.TryGetValue(pin.PinName, out var negBind) && negBind.Negated)
                result = !result;
        }
        else if (cn.Node.Pins.TryGetValue(pin.PinName, out var binding))
        {
            if (!string.IsNullOrWhiteSpace(binding.Expression))
                result = ReadBit(binding.Expression);
            if (binding.Negated)
                result = !result;
        }

        compiled.PinSignals[pin.PinSlot] = result;
        if (collect)
            LivePinStates[pin.PinKey] = result;
        return result;
    }

    private void SetCompiledBoolOut(CompiledNetwork compiled, int slot, string pinKey, bool value)
    {
        if (slot >= 0)
            compiled.PinSignals[slot] = value;
        if (CollectLiveOverlay && pinKey.Length > 0)
            LivePinStates[pinKey] = value;
    }

    private void EvaluateCompiledNetwork(CompiledNetwork compiled, double dt)
    {
        if (compiled.IsEmpty) return;
        if (compiled.HasCycle)
        {
            SetRuntimeError(0x8091, isSystemDiagnostic: true);
            LogDiagnostic(0x8091, PlcDiagSeverity.Error, "Runtime", "Skipped network execution due to cycle in Ladder graph.");
            return;
        }

        bool[] signals = compiled.PinSignals;
        Array.Clear(signals);
        signals[CompiledNetwork.RailOutSlot] = true;
        if (CollectLiveOverlay)
            LivePinStates[CompiledNetwork.RailOutPinKey] = true;

        var sortedNodes = compiled.SortedNodes;
        for (int i = 0; i < sortedNodes.Length; i++)
        {
            // Hoàn tất đánh giá toàn bộ nhánh song song trong cùng Network rồi mới nhảy theo _pendingJumpLabel ở ExecuteNetworkList
            if (CpuStopRequested || _returnRequested)
                break;

            EvaluateCompiledNode(compiled, sortedNodes[i], dt);
        }
    }

    private void EvaluateCompiledNode(CompiledNetwork compiled, CompiledNode cn, double dt)
    {
        var node = cn.Node;
        bool collect = CollectLiveOverlay;

        // =========================================================================
        // 0. NÚT NỐI ĐỒ THỊ (BRANCH JUNCTION / OR MERGE) & NHÁNH RỖNG (OPEN BRANCH STUB)
        // =========================================================================
        if (cn.Kind == LadderElementKind.OpenBranchStub)
        {
            bool stubIn = EvalCompiledBoolPin(compiled, cn, cn.IdxIn);
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = stubIn;
                LiveNodePowerOut[cn.NodeId] = stubIn;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, stubIn);
            return;
        }

        if (cn.Kind == LadderElementKind.BranchJunction)
        {
            bool merged = EvalCompiledBoolPin(compiled, cn, cn.IdxIn);
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = merged;
                LiveNodePowerOut[cn.NodeId] = merged;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, merged);
            return;
        }

        // =========================================================================
        // 0B. ĐƯỜNG NÓNG TIẾP ĐIỂM & CUỘN DÂY CƠ BẢN (KHÔNG QUA LEGACY PROXY)
        // =========================================================================
        if (cn.Kind is LadderElementKind.ContactNO or LadderElementKind.ContactNC or LadderElementKind.InvertRLO)
        {
            bool powerIn = EvalCompiledBoolPin(compiled, cn, cn.IdxPrimary);
            bool powerOut = cn.Kind switch
            {
                LadderElementKind.ContactNO => powerIn && ReadBit(node.Operand),
                LadderElementKind.ContactNC => powerIn && !ReadBit(node.Operand),
                _ => !powerIn
            };
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = powerIn;
                LiveNodePowerOut[cn.NodeId] = powerOut;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, powerOut);
            return;
        }

        if (cn.Kind is LadderElementKind.CoilOut or LadderElementKind.CoilNegate or LadderElementKind.CoilSet or LadderElementKind.CoilReset)
        {
            bool powerIn = EvalCompiledBoolPin(compiled, cn, cn.IdxPrimary);
            switch (cn.Kind)
            {
                case LadderElementKind.CoilOut:
                    WriteBit(node.Operand, powerIn);
                    break;
                case LadderElementKind.CoilNegate:
                    WriteBit(node.Operand, !powerIn);
                    break;
                case LadderElementKind.CoilSet:
                    if (powerIn) WriteBit(node.Operand, true);
                    break;
                case LadderElementKind.CoilReset:
                    if (powerIn) WriteBit(node.Operand, false);
                    break;
            }
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = powerIn;
                LiveNodePowerOut[cn.NodeId] = powerIn;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, powerIn);
            return;
        }

        // =========================================================================
        // 1. BIT LOGIC: RS (ƯU TIÊN SET) & SR (ƯU TIÊN RESET)
        // =========================================================================
        if (cn.Kind == LadderElementKind.FlipFlopRS)
        {
            bool r = EvalCompiledBoolPin(compiled, cn, cn.IdxR);
            bool s1 = EvalCompiledBoolPin(compiled, cn, cn.IdxS1);
            bool q = ReadBit(node.Operand);

            // Chuẩn TIA Portal RS: ưu tiên Set (nếu R=1 và S1=1 => Q=1)
            if (s1) q = true;
            else if (r) q = false;

            WriteBit(node.Operand, q);
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = r || s1;
                LiveNodePowerOut[cn.NodeId] = q;
                LiveNodeStatusText[cn.NodeId] = q ? "Q=1" : "Q=0";
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, q);
            return;
        }

        if (cn.Kind == LadderElementKind.FlipFlopSR)
        {
            bool s = EvalCompiledBoolPin(compiled, cn, cn.IdxS);
            bool r1 = EvalCompiledBoolPin(compiled, cn, cn.IdxR1);
            bool q = ReadBit(node.Operand);

            // Chuẩn TIA Portal SR: ưu tiên Reset (nếu S=1 và R1=1 => Q=0)
            if (r1) q = false;
            else if (s) q = true;

            WriteBit(node.Operand, q);
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = s || r1;
                LiveNodePowerOut[cn.NodeId] = q;
                LiveNodeStatusText[cn.NodeId] = q ? "Q=1" : "Q=0";
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, q);
            return;
        }

        // =========================================================================
        // 2. TIMER OPERATIONS (TON, TOF, TP, TONR + TIMER COILS)
        // =========================================================================
        if (cn.Kind is LadderElementKind.TimerTP or LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTONR
            or LadderElementKind.CoilTP or LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTONR)
        {
            EvaluateCompiledTimer(compiled, cn, dt);
            return;
        }

        // =========================================================================
        // 3. COUNTER OPERATIONS (CTU, CTD, CTUD)
        // =========================================================================
        if (cn.Kind is LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD)
        {
            EvaluateCompiledCounter(compiled, cn);
            return;
        }

        // =========================================================================
        // 4. COMPARATOR OPERATIONS (EN -> ENO = EN && (IN1 <op> IN2))
        // =========================================================================
        if (cn.Kind is LadderElementKind.CmpEqual or LadderElementKind.CmpNotEqual
            or LadderElementKind.CmpGreaterOrEqual or LadderElementKind.CmpLessOrEqual
            or LadderElementKind.CmpGreater or LadderElementKind.CmpLess)
        {
            bool en = EvalCompiledBoolPin(compiled, cn, cn.IdxEn);
            if (collect) LiveNodePowerIn[cn.NodeId] = en;

            PlcDataType? cmpDt = PlcDataTypeHelper.TryParse(node.DataType, out var parsedCmpDt) ? parsedCmpDt : null;
            var v1 = ReadTypedValue(node.GetPinExpression(PlcPinNames.In1), cmpDt);
            var v2 = ReadTypedValue(node.GetPinExpression(PlcPinNames.In2), cmpDt);
            bool isReal = cmpDt == PlcDataType.Real || v1.DataType == PlcDataType.Real || v2.DataType == PlcDataType.Real;

            double a = isReal ? v1.AsReal : v1.AsDouble;
            double b = isReal ? v2.AsReal : v2.AsDouble;
            bool hasNaN = double.IsNaN(a) || double.IsNaN(b);

            bool cmp = hasNaN
                ? cn.Kind == LadderElementKind.CmpNotEqual
                : cn.Kind switch
                {
                    LadderElementKind.CmpEqual => a == b,
                    LadderElementKind.CmpNotEqual => a != b,
                    LadderElementKind.CmpGreaterOrEqual => a >= b,
                    LadderElementKind.CmpLessOrEqual => a <= b,
                    LadderElementKind.CmpGreater => a > b,
                    LadderElementKind.CmpLess => a < b,
                    _ => false
                };

            bool eno = en && cmp;
            if (collect)
            {
                bool isTime = cmpDt == PlcDataType.Time || v1.DataType == PlcDataType.Time || v2.DataType == PlcDataType.Time;
                LiveNodeStatusText[cn.NodeId] = isTime
                    ? $"{OperandResolver.FormatTimeMs(v1.AsTimeMs)} / {OperandResolver.FormatTimeMs(v2.AsTimeMs)}"
                    : $"{FmtNum(a)} / {FmtNum(b)}";
                LiveNodePowerOut[cn.NodeId] = eno;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, eno);
            return;
        }

        if (cn.Kind is LadderElementKind.InRange or LadderElementKind.OutRange)
        {
            bool en = EvalCompiledBoolPin(compiled, cn, cn.IdxEn);
            if (collect) LiveNodePowerIn[cn.NodeId] = en;

            PlcDataType? rngDt = PlcDataTypeHelper.TryParse(node.DataType, out var parsedRngDt) ? parsedRngDt : null;
            var vVal = ReadTypedValue(node.GetPinExpression(PlcPinNames.Val), rngDt);
            var vMin = ReadTypedValue(node.GetPinExpression(PlcPinNames.Min), rngDt);
            var vMax = ReadTypedValue(node.GetPinExpression(PlcPinNames.Max), rngDt);
            bool isReal = rngDt == PlcDataType.Real || vVal.DataType == PlcDataType.Real || vMin.DataType == PlcDataType.Real || vMax.DataType == PlcDataType.Real;

            double val = isReal ? vVal.AsReal : vVal.AsDouble;
            double min = isReal ? vMin.AsReal : vMin.AsDouble;
            double max = isReal ? vMax.AsReal : vMax.AsDouble;
            bool hasNaN = double.IsNaN(val) || double.IsNaN(min) || double.IsNaN(max);

            bool ok = !hasNaN && (cn.Kind == LadderElementKind.InRange
                ? (val >= min && val <= max)
                : (val < min || val > max));

            bool eno = en && ok;
            if (collect)
            {
                bool isTime = rngDt == PlcDataType.Time || vVal.DataType == PlcDataType.Time || vMin.DataType == PlcDataType.Time || vMax.DataType == PlcDataType.Time;
                LiveNodeStatusText[cn.NodeId] = isTime
                    ? $"{OperandResolver.FormatTimeMs(vVal.AsTimeMs)} [{OperandResolver.FormatTimeMs(vMin.AsTimeMs)}..{OperandResolver.FormatTimeMs(vMax.AsTimeMs)}]"
                    : $"{FmtNum(val)} [{FmtNum(min)}..{FmtNum(max)}]";
                LiveNodePowerOut[cn.NodeId] = eno;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, eno);
            return;
        }

        // =========================================================================
        // 5. WORD SEL & CTRL_PWM (CÁC KHỐI CÓ THÊM CHÂN BOOLEAN PHỤ G / ENABLE)
        // =========================================================================
        if (cn.Kind == LadderElementKind.WordSel)
        {
            bool en = EvalCompiledBoolPin(compiled, cn, cn.IdxEn);
            bool g = EvalCompiledBoolPin(compiled, cn, cn.IdxG);
            if (collect) LiveNodePowerIn[cn.NodeId] = en;
            if (!en)
            {
                if (collect) LiveNodePowerOut[cn.NodeId] = false;
                SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, false);
                return;
            }
            PlcDataType targetDt = ResolveGraphBoxTargetType(node, PlcPinNames.Out, PlcPinNames.In0);
            var chosen = ReadTypedValue(g ? node.GetPinExpression(PlcPinNames.In1) : node.GetPinExpression(PlcPinNames.In0), targetDt);
            WriteTypedValue(node.GetPinExpression(PlcPinNames.Out), chosen);
            if (collect)
            {
                LiveNodeStatusText[cn.NodeId] = $"= {chosen.Format(PlcWatchFormat.Auto)}";
                LiveNodePowerOut[cn.NodeId] = true;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, true);
            return;
        }

        if (cn.Kind == LadderElementKind.CtrlPwm)
        {
            bool en = EvalCompiledBoolPin(compiled, cn, cn.IdxEn);
            if (collect) LiveNodePowerIn[cn.NodeId] = en;

            bool hasEnableWire = cn.IdxEnable >= 0 && cn.BoolInputs[cn.IdxEnable].SourceSlots.Length > 0;
            bool enableWiredOrBound = hasEnableWire ||
                                      (node.Pins.TryGetValue(PlcPinNames.Enable, out var eb) &&
                                       (!string.IsNullOrWhiteSpace(eb.Expression) || eb.Negated));
            bool enableSig = enableWiredOrBound ? EvalCompiledBoolPin(compiled, cn, cn.IdxEnable) : true;
            if (!enableWiredOrBound && collect && cn.IdxEnable >= 0)
                LivePinStates[cn.BoolInputs[cn.IdxEnable].PinKey] = true;

            bool eno = ExecuteCtrlPwm(
                cn.NodeId,
                en,
                node.GetPinExpression(PlcPinNames.Pwm),
                enableSig,
                node.GetPinExpression(PlcPinNames.Freq),
                node.GetPinExpression(PlcPinNames.Status));
            if (collect) LiveNodePowerOut[cn.NodeId] = eno;
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, eno);
            return;
        }

        // =========================================================================
        // 6. TOÀN BỘ CÁC LỆNH ĐƠN ĐẦU VÀO LOGIC (MATH, MOVE, EXTENDED...) — DÙNG LEGACY PROXY ĐÃ CACHE
        // =========================================================================
        bool pIn = EvalCompiledBoolPin(compiled, cn, cn.IdxPrimary);
        if (collect) LiveNodePowerIn[cn.NodeId] = pIn;

        cn.EnsureLegacyProxySynced();
        bool pOut = EvaluateNode(cn.LegacyProxy, pIn, dt);

        if (collect) LiveNodePowerOut[cn.NodeId] = pOut;
        SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, pOut);
    }

    private void EvaluateCompiledTimer(CompiledNetwork compiled, CompiledNode cn, double dt)
    {
        var node = cn.Node;
        bool collect = CollectLiveOverlay;
        bool inSig = EvalCompiledBoolPin(compiled, cn, cn.IdxIn);
        bool resetSig = cn.Kind == LadderElementKind.TimerTONR && EvalCompiledBoolPin(compiled, cn, cn.IdxR);
        if (collect) LiveNodePowerIn[cn.NodeId] = inSig;

        string rawDbKey = ResolveRuntimeAddress(node.Operand);
        if (string.IsNullOrWhiteSpace(rawDbKey) || rawDbKey == "<???>")
        {
            if (collect) LiveNodePowerOut[cn.NodeId] = false;
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, false);
            return;
        }
        string dbKey = ScopeInstanceDbKey(rawDbKey);

        if (!TimerDbs.TryGetValue(dbKey, out var st))
            TimerDbs[dbKey] = st = new PlcTimerDbState();

        // Đọc động giá trị đặt PT từ hằng số (T#...) hoặc biến nhớ (VD: %MD12)
        TryReadTimeSeconds(node.GetPinExpression(PlcPinNames.Pt), out double ptSec);
        if (ptSec < 0.0 || double.IsNaN(ptSec) || double.IsInfinity(ptSec)) ptSec = 0.0;

        st.In = inSig;
        st.PresetSeconds = ptSec;

        switch (cn.Kind)
        {
            case LadderElementKind.TimerTON:
            case LadderElementKind.CoilTON:
                st.LatchedPresetSeconds = ptSec;
                if (inSig)
                {
                    if (!st.PrevIn)
                        st.ElapsedSeconds = Math.Min(ptSec, dt);
                    else
                        st.ElapsedSeconds = Math.Min(ptSec, st.ElapsedSeconds + dt);

                    st.Q = st.ElapsedSeconds >= ptSec - 1e-9;
                }
                else
                {
                    st.ElapsedSeconds = 0.0;
                    st.Q = false;
                }
                break;

            case LadderElementKind.TimerTOF:
            case LadderElementKind.CoilTOF:
                st.LatchedPresetSeconds = ptSec;
                if (inSig)
                {
                    st.ElapsedSeconds = 0.0;
                    st.Q = true;
                    st.TimingActive = false;
                }
                else
                {
                    if (st.PrevIn)
                    {
                        if (ptSec <= 0.0)
                        {
                            st.ElapsedSeconds = 0.0;
                            st.Q = false;
                            st.TimingActive = false;
                        }
                        else
                        {
                            st.ElapsedSeconds = 0.0;
                            st.Q = true;
                            st.TimingActive = true;
                        }
                    }
                    else if (st.TimingActive)
                    {
                        st.ElapsedSeconds = Math.Min(ptSec, st.ElapsedSeconds + dt);
                        if (st.ElapsedSeconds >= ptSec - 1e-9)
                        {
                            st.Q = false;
                            st.TimingActive = false;
                        }
                    }
                }
                break;

            case LadderElementKind.TimerTP:
            case LadderElementKind.CoilTP:
                if (inSig && !st.PrevIn && !st.PulseActive)
                {
                    st.LatchedPresetSeconds = ptSec;
                    if (st.LatchedPresetSeconds > 0.0)
                    {
                        st.ElapsedSeconds = 0.0;
                        st.PulseActive = true;
                        st.Q = true;
                    }
                    else
                    {
                        st.ElapsedSeconds = 0.0;
                        st.PulseActive = false;
                        st.Q = false;
                    }
                }
                else if (st.PulseActive)
                {
                    double effPt = st.LatchedPresetSeconds;
                    st.ElapsedSeconds = Math.Min(effPt, st.ElapsedSeconds + dt);
                    if (st.ElapsedSeconds >= effPt - 1e-9)
                    {
                        st.Q = false;
                        st.PulseActive = false;
                    }
                }
                else if (!inSig)
                {
                    st.ElapsedSeconds = 0.0;
                }
                break;

            case LadderElementKind.TimerTONR:
            case LadderElementKind.CoilTONR:
                st.LatchedPresetSeconds = ptSec;
                if (resetSig)
                {
                    st.ElapsedSeconds = 0.0;
                    st.Q = false;
                }
                else if (inSig)
                {
                    st.ElapsedSeconds = Math.Min(ptSec, st.ElapsedSeconds + dt);
                    st.Q = st.ElapsedSeconds >= ptSec - 1e-9;
                }
                else
                {
                    st.ElapsedSeconds = Math.Min(st.ElapsedSeconds, ptSec);
                    st.Q = st.ElapsedSeconds >= ptSec - 1e-9;
                }
                break;
        }

        st.PrevIn = inSig;

        // Xuất thời gian đã trôi qua ET (ms, kiểu Time) ra chân ET nếu người dùng có gán địa chỉ Tag (VD: %MD16)
        string etTarget = node.GetPinExpression(PlcPinNames.Et);
        if (!string.IsNullOrWhiteSpace(etTarget))
            WriteTypedValue(etTarget, PlcValue.FromTimeMs((int)Math.Round(st.ElapsedSeconds * 1000.0)));

        if (collect)
        {
            LiveNodeStatusText[cn.NodeId] = FormatElapsedTime(st.ElapsedSeconds);
            LiveNodePowerOut[cn.NodeId] = st.Q;
        }
        SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, st.Q);
    }

    private void EvaluateCompiledCounter(CompiledNetwork compiled, CompiledNode cn)
    {
        var node = cn.Node;
        bool collect = CollectLiveOverlay;
        string rawDbKey = ResolveRuntimeAddress(node.Operand);
        if (string.IsNullOrWhiteSpace(rawDbKey) || rawDbKey == "<???>")
        {
            if (collect)
            {
                LiveNodePowerIn[cn.NodeId] = false;
                LiveNodePowerOut[cn.NodeId] = false;
            }
            SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, false);
            if (cn.Kind == LadderElementKind.CounterCTUD)
                SetCompiledBoolOut(compiled, cn.OutSlotSecondary, cn.OutPinKeySecondary, false);
            return;
        }
        string dbKey = ScopeInstanceDbKey(rawDbKey);

        if (!CounterDbs.TryGetValue(dbKey, out var st))
            CounterDbs[dbKey] = st = new PlcCounterDbState();

        PlcDataType counterDt = PlcDataTypeHelper.TryParse(node.DataType, out var parsedDt) &&
                                !PlcDataTypeHelper.IsFloatingPoint(parsedDt) && parsedDt != PlcDataType.Bool
            ? parsedDt
            : PlcDataType.Int;
        st.DataType = counterDt;

        var (minD, maxD) = PlcDataTypeHelper.GetNumericBounds(counterDt);
        long minBound = (long)minD;
        long maxBound = (long)maxD;

        long pv = Math.Clamp((long)Math.Round(ReadNumber(node.GetPinExpression(PlcPinNames.Pv), counterDt)), minBound, maxBound);
        st.Pv = pv;
        st.Cv = Math.Clamp(st.Cv, minBound, maxBound);

        string cvTarget = node.GetPinExpression(PlcPinNames.Cv);

        switch (cn.Kind)
        {
            case LadderElementKind.CounterCTU:
            {
                bool cu = EvalCompiledBoolPin(compiled, cn, cn.IdxCu);
                bool r = EvalCompiledBoolPin(compiled, cn, cn.IdxR);
                st.Cu = cu;
                st.R = r;

                if (r)
                    st.Cv = 0;
                else if (cu && !st.PrevCu && st.Cv < maxBound)
                    st.Cv++;

                st.PrevCu = cu;
                st.Qu = st.Cv >= pv;
                st.Qd = st.Cv <= 0;
                WriteCounterCvIfBound(cvTarget, st.Cv, counterDt);

                if (collect)
                {
                    LiveNodePowerIn[cn.NodeId] = cu;
                    LiveNodePowerOut[cn.NodeId] = st.Qu;
                    LiveNodeStatusText[cn.NodeId] = $"CV: {st.Cv}";
                }
                SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, st.Qu);
                break;
            }

            case LadderElementKind.CounterCTD:
            {
                bool cd = EvalCompiledBoolPin(compiled, cn, cn.IdxCd);
                bool ld = EvalCompiledBoolPin(compiled, cn, cn.IdxLd);
                st.Cd = cd;
                st.Ld = ld;

                if (ld)
                    st.Cv = pv;
                else if (cd && !st.PrevCd && st.Cv > minBound)
                    st.Cv--;

                st.PrevCd = cd;
                st.Qd = st.Cv <= 0;
                st.Qu = st.Cv >= pv;
                WriteCounterCvIfBound(cvTarget, st.Cv, counterDt);

                if (collect)
                {
                    LiveNodePowerIn[cn.NodeId] = cd;
                    LiveNodePowerOut[cn.NodeId] = st.Qd;
                    LiveNodeStatusText[cn.NodeId] = $"CV: {st.Cv}";
                }
                SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, st.Qd);
                break;
            }

            case LadderElementKind.CounterCTUD:
            {
                bool cu = EvalCompiledBoolPin(compiled, cn, cn.IdxCu);
                bool cd = EvalCompiledBoolPin(compiled, cn, cn.IdxCd);
                bool r = EvalCompiledBoolPin(compiled, cn, cn.IdxR);
                bool ld = EvalCompiledBoolPin(compiled, cn, cn.IdxLd);
                st.Cu = cu;
                st.Cd = cd;
                st.R = r;
                st.Ld = ld;

                if (r)
                    st.Cv = 0;
                else if (ld)
                    st.Cv = pv;
                else
                {
                    bool up = cu && !st.PrevCu;
                    bool down = cd && !st.PrevCd;
                    if (up != down)
                    {
                        if (up && st.Cv < maxBound) st.Cv++;
                        else if (down && st.Cv > minBound) st.Cv--;
                    }
                }

                st.PrevCu = cu;
                st.PrevCd = cd;
                st.Qu = st.Cv >= pv;
                st.Qd = st.Cv <= 0;
                WriteCounterCvIfBound(cvTarget, st.Cv, counterDt);

                if (collect)
                {
                    LiveNodePowerIn[cn.NodeId] = cu || cd;
                    LiveNodePowerOut[cn.NodeId] = st.Qu;
                    LiveNodeStatusText[cn.NodeId] = $"CV: {st.Cv}|QD:{(st.Qd ? "1" : "0")}";
                }
                SetCompiledBoolOut(compiled, cn.OutSlotPrimary, cn.OutPinKeyPrimary, st.Qu);
                SetCompiledBoolOut(compiled, cn.OutSlotSecondary, cn.OutPinKeySecondary, st.Qd);
                break;
            }
        }
    }

    private void WriteCounterCvIfBound(string cvTarget, long cv, PlcDataType counterDt)
    {
        if (string.IsNullOrWhiteSpace(cvTarget)) return;
        if (PlcValue.TryFromDouble(cv, counterDt, out var cvVal))
            WriteTypedValue(cvTarget, cvVal);
        else
            WriteNumber(cvTarget, cv);
    }

    private PlcDataType ResolveGraphBoxTargetType(LadderGraphNode node, string outPin, string inPin, PlcDataType fallback = PlcDataType.Int)
    {
        if (!string.IsNullOrWhiteSpace(node.DataType) && PlcDataTypeHelper.TryParse(node.DataType, out var explicitDt))
            return explicitDt;

        var outOp = ResolveOp(node.GetPinExpression(outPin));
        if (outOp.IsValid && !outOp.IsBitAccess)
            return outOp.InferredType;

        var inOp = ResolveOp(node.GetPinExpression(inPin));
        if (inOp.IsValid && !inOp.IsBitAccess)
            return inOp.InferredType;

        return fallback;
    }
}
