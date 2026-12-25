using WiringSim.Core.Services;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Bộ biên dịch đồ thị có hướng (DAG Compiler) cho PLC Ladder chuẩn Siemens TIA Portal:
/// - Kiểm tra chu trình (Cycle detection), liên kết chân BooleanFlow hợp lệ, nhánh hở không có ngõ ra.
/// - Kiểm tra toán hạng cho toàn bộ chân theo PlcPinSchema (hằng số hoặc Tag %I/%Q/%M/%DB, PT động, ET/CV ghi được).
/// - Kiểm tra trùng %DB, đích nhảy LABEL và vòng lặp nhảy vô hạn.
/// </summary>
public static partial class PlcProgramCompiler
{
    public static PlcCompileResult CompileGraphProgram(PlcProgramModel program)
    {
        var result = new PlcCompileResult();

        ValidateCpuAndDataBlockConfiguration(program, result);

        if (program.Networks.Count == 0)
        {
            result.Diagnostics.Add(new PlcDiagnostic(false, 0, null, LocalizationManager.Get("Str.Plc.WarnNoNetworks")));
            return result;
        }

        var seenDbs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        // Lượt 1: OB1
        CompileNetworkList(program, program.Networks, blockPrefix: null, warnEmpty: true, seenDbs, result);

        // Lượt 2: Các khối bổ sung (OB100 Startup, FC, FB)
        foreach (var blk in program.AdditionalBlocks)
        {
            CompileNetworkList(program, blk.Networks, blockPrefix: $"[{blk.DisplayLabel}] ", warnEmpty: false, seenDbs, result);
        }

        return result;
    }

    private static void CompileNetworkList(
        PlcProgramModel program,
        List<LadderNetwork> networks,
        string? blockPrefix,
        bool warnEmpty,
        Dictionary<string, int> seenDbs,
        PlcCompileResult result)
    {
        var resolvedGraphs = new List<LadderNetworkGraph>(networks.Count);
        var definedLabels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seenCoils = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < networks.Count; i++)
        {
            var g = networks[i].ResolveEffectiveGraph();
            resolvedGraphs.Add(g);
            CollectGraphLabels(g, i + 1, definedLabels, result);
        }

        for (int i = 0; i < networks.Count; i++)
        {
            int netNum = i + 1;
            var graph = resolvedGraphs[i];
            if (graph.IsEmpty)
            {
                if (warnEmpty)
                {
                    result.Diagnostics.Add(new PlcDiagnostic(false, netNum, null,
                        LocalizationManager.Format("Str.Plc.WarnEmptyNetwork", netNum)));
                }
                continue;
            }

            ValidateNetworkGraph(program, graph, netNum, blockPrefix ?? string.Empty, seenDbs, definedLabels, seenCoils, result);
        }
    }

    private static void CollectGraphLabels(
        LadderNetworkGraph graph,
        int netNum,
        Dictionary<string, int> labels,
        PlcCompileResult result)
    {
        foreach (var node in graph.Nodes)
        {
            if (node.Kind != LadderElementKind.Label || string.IsNullOrWhiteSpace(node.Operand))
                continue;

            string lbl = node.Operand.Trim();
            var incoming = graph.GetIncomingConnections(node.Id).ToList();
            bool directlyOnRail = incoming.Count > 0 &&
                                  incoming.All(c => c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase));

            if (!directlyOnRail)
            {
                result.Diagnostics.Add(new PlcDiagnostic(true, netNum, node.Id,
                    LocalizationManager.Format("Str.Plc.ErrLabelPosition", netNum, lbl)));
            }

            if (labels.TryGetValue(lbl, out int prevNet))
            {
                result.Diagnostics.Add(new PlcDiagnostic(true, netNum, node.Id,
                    LocalizationManager.Format("Str.Plc.ErrDuplicateLabel", netNum, lbl, prevNet)));
            }
            else
            {
                labels[lbl] = netNum;
            }
        }
    }

    private static void ValidateNetworkGraph(
        PlcProgramModel program,
        LadderNetworkGraph graph,
        int netNum,
        string blockPrefix,
        Dictionary<string, int> seenDbs,
        Dictionary<string, int> definedLabels,
        Dictionary<string, int> seenCoils,
        PlcCompileResult result)
    {
        void AddErr(string? nodeId, string msg, string? code = null) =>
            result.Diagnostics.Add(new PlcDiagnostic(true, netNum, nodeId, $"{blockPrefix}{msg}", code));

        void AddWarn(string? nodeId, string msg, string? code = null) =>
            result.Diagnostics.Add(new PlcDiagnostic(false, netNum, nodeId, $"{blockPrefix}{msg}", code));

        // 0. Kiểm tra Id rỗng / trùng Id trước khi sắp xếp Topo
        var seenNodeIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool hasIdError = false;
        foreach (var n in graph.Nodes)
        {
            if (string.IsNullOrWhiteSpace(n.Id))
            {
                AddErr(null, LocalizationManager.Format("Str.Plc.ErrEmptyNodeId", netNum));
                hasIdError = true;
            }
            else if (!seenNodeIds.Add(n.Id))
            {
                AddErr(n.Id, LocalizationManager.Format("Str.Plc.ErrDuplicateNodeId", netNum, n.Id));
                hasIdError = true;
            }
        }
        if (hasIdError) return;

        // 1. Kiểm tra chu trình (DAG Cycle Detection) & Sắp xếp Topo
        if (!graph.TryTopologicalSort(out var sorted, out var cycleIds))
        {
            AddErr(cycleIds.FirstOrDefault(), LocalizationManager.Format("Str.Plc.ErrGraphCycle", netNum));
            return;
        }

        var nodeMap = new Dictionary<string, LadderGraphNode>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in sorted)
            nodeMap[n.Id] = n;

        // 2. Kiểm tra tính hợp lệ của từng cạnh kết nối (Connection)
        var incomingByNode = new Dictionary<string, List<LadderConnection>>(StringComparer.OrdinalIgnoreCase);
        var outgoingByNode = new Dictionary<string, List<LadderConnection>>(StringComparer.OrdinalIgnoreCase);
        foreach (var n in sorted)
        {
            incomingByNode[n.Id] = new List<LadderConnection>();
            outgoingByNode[n.Id] = new List<LadderConnection>();
        }

        foreach (var conn in graph.Connections)
        {
            if (nodeMap.TryGetValue(conn.ToNodeId, out var targetCheck) &&
                targetCheck.Kind == LadderElementKind.OpenBranchStub &&
                conn.ToPin.Equals(PlcPinNames.In, StringComparison.OrdinalIgnoreCase))
            {
                // Bỏ qua cạnh đi vào IN của nút nhánh rỗng OpenBranchStub khi biên dịch
                continue;
            }

            bool fromRail = conn.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase);
            if (!fromRail)
            {
                if (!nodeMap.TryGetValue(conn.FromNodeId, out var fromNode))
                {
                    AddErr(null, $"NW{netNum}: Connection '{conn.Id}' references missing source node '{conn.FromNodeId}'.");
                    continue;
                }
                if (fromNode.Kind == LadderElementKind.OpenBranchStub)
                    continue;
                if (!PlcPinSchema.IsBooleanFlowOutputPin(fromNode.Kind, conn.FromPin))
                {
                    AddErr(fromNode.Id, $"NW{netNum}: Pin '{conn.FromPin}' on {fromNode.Kind} is not a valid BooleanFlow output pin.");
                    continue;
                }
                outgoingByNode[fromNode.Id].Add(conn);
            }

            if (!nodeMap.TryGetValue(conn.ToNodeId, out var toNode))
            {
                AddErr(null, $"NW{netNum}: Connection '{conn.Id}' references missing target node '{conn.ToNodeId}'.");
                continue;
            }
            if (!PlcPinSchema.IsBooleanFlowInputPin(toNode.Kind, conn.ToPin))
            {
                AddErr(toNode.Id, $"NW{netNum}: Pin '{conn.ToPin}' on {toNode.Kind} is not a valid BooleanFlow input pin.");
                continue;
            }
            incomingByNode[toNode.Id].Add(conn);
        }

        // 3. Duyệt theo thứ tự Topo: kiểm tra điều kiện đầu vào, quy tắc vị trí & toán hạng từng chân Pin
        var hasConditionBefore = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        var branchTerminatedByOutput = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        bool networkHasAnyOutputOrLabel = false;

        foreach (var node in sorted)
        {
            var inc = incomingByNode[node.Id];
            var outc = outgoingByNode[node.Id];

            if (node.Kind == LadderElementKind.OpenBranchStub)
            {
                hasConditionBefore[node.Id] = false;
                branchTerminatedByOutput[node.Id] = false;
                continue;
            }

            if (node.Kind == LadderElementKind.BranchJunction)
            {
                if (node.Operand is "__EMPTY_PARALLEL__" or "__EMPTY_SUBBRANCH__")
                {
                    AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrEmptyParallel", netNum));
                }

                bool anyCond = inc.Any(c =>
                    !c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                    hasConditionBefore.GetValueOrDefault(c.FromNodeId));
                hasConditionBefore[node.Id] = anyCond;

                bool allOut = inc.Count > 0 && inc.All(c =>
                    !c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                    branchTerminatedByOutput.GetValueOrDefault(c.FromNodeId));
                // Nếu BranchJunction đi tiếp ra phía sau (VD: gộp nhánh sau TON.Q với tiếp điểm song song trước khi vào Coil — Ảnh 6 TIA Portal)
                // thì hoàn toàn hợp lệ; chỉ báo lỗi nhánh hở nếu bản thân BranchJunction là điểm kết thúc (outc.Count == 0) mà vẫn có nhánh chưa có ngõ ra.
                branchTerminatedByOutput[node.Id] = allOut;
                continue;
            }

            if (node.Kind == LadderElementKind.EmptyBox)
            {
                AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrEmptyBoxUnresolved", netNum, node.Operand));
                hasConditionBefore[node.Id] = false;
                branchTerminatedByOutput[node.Id] = false;
                continue;
            }

            // Kiểm tra chân BooleanFlow bắt buộc đã nối nguồn hay chưa
            var flowInputs = PlcPinSchema.GetBooleanFlowInputPins(node.Kind);
            bool anyFlowConnectedOrBound = false;
            foreach (var pinDef in flowInputs)
            {
                bool wired = inc.Any(c => c.ToPin.Equals(pinDef.Name, StringComparison.OrdinalIgnoreCase));
                bool bound = !string.IsNullOrWhiteSpace(node.GetPinExpression(pinDef.Name));
                if (wired || bound) anyFlowConnectedOrBound = true;

                if (pinDef.IsRequired && !wired && !(pinDef.AllowDirectOperand && bound))
                {
                    AddErr(node.Id, $"NW{netNum}: Required Boolean pin '{pinDef.Name}' on {node.Kind} is not connected.");
                }

                // Nếu chân phụ không nối dây mà gán trực tiếp toán hạng bit -> kiểm tra tính hợp lệ của địa chỉ bit
                if (!wired && bound && pinDef.AllowDirectOperand)
                {
                    string rawExpr = node.GetPinExpression(pinDef.Name);
                    if (!IsValidBitAddress(rawExpr, allowInputsAndDb: true, out string bitErr, out string? bitCode, program))
                        AddErr(node.Id, $"NW{netNum} ({pinDef.Name}): {bitErr}", bitCode);
                }
            }

            // RS, SR, CTUD có tất cả chân BooleanFlow tùy chọn từng chân nhưng bắt buộc phải có ít nhất 1 chân được nối hoặc gán
            if (!anyFlowConnectedOrBound && flowInputs.Count > 0)
            {
                AddErr(node.Id, $"NW{netNum}: Block {node.Kind} has no connected or bound Boolean input pin.");
            }

            // Tính trạng thái có điều kiện phía trước (công nhận tiếp điểm, so sánh, RS/SR, Timer, Counter, R_TRIG/F_TRIG và các khối có ENO/Q)
            bool condBefore = inc.Any(c =>
                !c.FromNodeId.Equals(LadderNetworkGraph.PowerRailNodeId, StringComparison.OrdinalIgnoreCase) &&
                (hasConditionBefore.GetValueOrDefault(c.FromNodeId) ||
                 (nodeMap.TryGetValue(c.FromNodeId, out var fn) && ProducesConditionalRlo(fn))));

            // Quy tắc vị trí chuẩn LAD
            if (node.Kind is LadderElementKind.PTrig or LadderElementKind.NTrig)
            {
                if (!condBefore || outc.Count == 0)
                {
                    string sym = node.Kind == LadderElementKind.PTrig ? "P_TRIG" : "N_TRIG";
                    AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrTrigPosition", netNum, sym));
                }
            }
            else if (node.Kind is LadderElementKind.SetBitField or LadderElementKind.ResetBitField)
            {
                if (outc.Count > 0)
                {
                    string sym = node.Kind == LadderElementKind.SetBitField ? "SET_BF" : "RESET_BF";
                    AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrBitFieldPosition", netNum, sym));
                }
            }

            // Cảnh báo trùng cuộn hút (Double-Coil Warning, IsError = false) cho CoilOut / CoilNegate
            if (node.Kind is LadderElementKind.CoilOut or LadderElementKind.CoilNegate)
            {
                var coilOp = OperandResolver.Resolve(node.Operand, program);
                string coilKey = coilOp.IsValid && coilOp.IsBitAccess
                    ? coilOp.NormalizedText
                    : PlcAddressHelper.NormalizeAddress(node.Operand);
                if (!string.IsNullOrWhiteSpace(coilKey) && coilKey != "<???>")
                {
                    if (seenCoils.TryGetValue(coilKey, out int prevNet))
                    {
                        AddWarn(node.Id, LocalizationManager.Format("Str.Plc.WarnDoubleCoil", netNum, coilKey, prevNet));
                    }
                    else
                    {
                        seenCoils[coilKey] = netNum;
                    }
                }
            }

            bool isOutOrLbl = node.IsOutputOrAction || node.Kind == LadderElementKind.Label;
            if (isOutOrLbl) networkHasAnyOutputOrLabel = true;

            hasConditionBefore[node.Id] = condBefore || ProducesConditionalRlo(node);
            branchTerminatedByOutput[node.Id] = isOutOrLbl;

            // Kiểm tra chi tiết toán hạng & từng chân ValueParameter
            ValidateGraphNodeOperands(program, node, netNum, condBefore, seenDbs, definedLabels, (msg, code) => AddErr(node.Id, msg, code));
        }

        // 4. Kiểm tra các nhánh kết thúc hở (Sink node không phải Output/Action/Label)
        if (!networkHasAnyOutputOrLabel)
        {
            AddErr(sorted[^1].Id, LocalizationManager.Format("Str.Plc.ErrOpenBranchNoOutput", netNum));
            return;
        }

        foreach (var node in sorted)
        {
            if (outgoingByNode[node.Id].Count > 0) continue;
            if (node.Kind is LadderElementKind.EmptyBox or LadderElementKind.OpenBranchStub) continue;

            if (node.Kind == LadderElementKind.OpenBranchStub)
            {
                hasConditionBefore[node.Id] = false;
                branchTerminatedByOutput[node.Id] = false;
                continue;
            }

            if (node.Kind == LadderElementKind.BranchJunction)
            {
                if (!branchTerminatedByOutput.GetValueOrDefault(node.Id))
                    AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrOpenBranchNoOutput", netNum));
                continue;
            }

            if (!node.IsOutputOrAction && node.Kind != LadderElementKind.Label)
            {
                AddErr(node.Id, LocalizationManager.Format("Str.Plc.ErrOpenBranchNoOutput", netNum));
            }
        }
    }

    private static bool ProducesConditionalRlo(LadderGraphNode node)
    {
        if (node.Kind is LadderElementKind.BranchJunction or LadderElementKind.OpenBranchStub or LadderElementKind.Label or LadderElementKind.EmptyBox)
            return false;

        if (!node.IsOutputOrAction)
            return true;

        if (node.Kind is LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR
            or LadderElementKind.TimerTP or LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTONR
            or LadderElementKind.CoilTP or LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTONR
            or LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD
            or LadderElementKind.RTrig or LadderElementKind.FTrig)
            return true;

        return PlcPinSchema.GetBooleanFlowOutputPins(node.Kind).Any(p =>
            p.Name.Equals(PlcPinNames.Q, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Equals(PlcPinNames.Qu, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Equals(PlcPinNames.Qd, StringComparison.OrdinalIgnoreCase) ||
            p.Name.Equals(PlcPinNames.Eno, StringComparison.OrdinalIgnoreCase));
    }

    private static void ValidateGraphNodeOperands(
        PlcProgramModel program,
        LadderGraphNode node,
        int netNum,
        bool hasConditionBefore,
        Dictionary<string, int> seenDbs,
        Dictionary<string, int> definedLabels,
        Action<string, string?> errWithCode)
    {
        void err(string msg) => errWithCode(msg, null);
        string Pin(string name) => node.GetPinExpression(name);

        switch (node.Kind)
        {
            case LadderElementKind.ContactNO:
            case LadderElementKind.ContactNC:
                if (!IsValidBitAddress(node.Operand, allowInputsAndDb: true, out string cErr, out string? cCode, program))
                    errWithCode($"NW{netNum}: {cErr}", cCode);
                break;

            case LadderElementKind.InvertRLO:
            case LadderElementKind.Return:
            case LadderElementKind.ReTrigr:
            case LadderElementKind.StopCpu:
                break;

            case LadderElementKind.CoilOut:
            case LadderElementKind.CoilNegate:
            case LadderElementKind.CoilSet:
            case LadderElementKind.CoilReset:
            case LadderElementKind.PTrig:
            case LadderElementKind.NTrig:
                if (!IsValidBitAddress(node.Operand, allowInputsAndDb: false, out string qErr, out string? qCode, program))
                    errWithCode($"NW{netNum}: {qErr}", qCode);
                break;

            case LadderElementKind.EdgePositive:
            case LadderElementKind.EdgeNegative:
            case LadderElementKind.CoilEdgePositive:
            case LadderElementKind.CoilEdgeNegative:
            {
                string mBit = Pin(PlcPinNames.MBit);
                bool allowReadOnlyAddr = node.Kind is LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative && !string.IsNullOrWhiteSpace(mBit);
                if (!IsValidBitAddress(node.Operand, allowInputsAndDb: allowReadOnlyAddr, out string eErr, out string? eCode, program))
                    errWithCode($"NW{netNum}: {eErr}", eCode);
                if (!string.IsNullOrWhiteSpace(mBit) && !IsValidBitAddress(mBit, allowInputsAndDb: false, out string mErr, out string? mCode, program))
                    errWithCode($"NW{netNum} (M-Bit): {mErr}", mCode);
                break;
            }

            case LadderElementKind.SetBitField:
            case LadderElementKind.ResetBitField:
                if (!IsValidBitAddress(node.Operand, allowInputsAndDb: false, out string bfErr, out string? bfCode, program))
                    errWithCode($"NW{netNum}: {bfErr}", bfCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.N), false, out string nErr, out string? nCode, program))
                    errWithCode($"NW{netNum} (N): {nErr}", nCode);
                break;

            case LadderElementKind.FlipFlopSR:
            case LadderElementKind.FlipFlopRS:
                if (!IsValidBitAddress(node.Operand, allowInputsAndDb: false, out string ffErr, out string? ffCode, program))
                    errWithCode($"NW{netNum} (Q): {ffErr}", ffCode);
                ValidateSecondaryFlowPinExpressions(program, node, netNum, errWithCode);
                break;

            case LadderElementKind.RTrig:
            case LadderElementKind.FTrig:
                CheckDbUnique(program, node.Operand, netNum, seenDbs, errWithCode);
                break;

            case LadderElementKind.TimerTP:
            case LadderElementKind.TimerTON:
            case LadderElementKind.TimerTOF:
            case LadderElementKind.TimerTONR:
            case LadderElementKind.CoilTP:
            case LadderElementKind.CoilTON:
            case LadderElementKind.CoilTOF:
            case LadderElementKind.CoilTONR:
            {
                CheckDbUnique(program, node.Operand, netNum, seenDbs, errWithCode);
                string pt = Pin(PlcPinNames.Pt);
                if (!IsValidTimeOperand(pt, out _, out string? ptCode, program))
                    errWithCode(LocalizationManager.Format("Str.Plc.ErrInvalidPt", netNum, pt), ptCode);
                string et = Pin(PlcPinNames.Et);
                if (!string.IsNullOrWhiteSpace(et))
                {
                    if (!IsValidNumericOrAddress(et, true, out string etErr, out string? etCode, program))
                    {
                        errWithCode($"NW{netNum} (ET): {etErr}", etCode);
                    }
                    else
                    {
                        var etOp = OperandResolver.Resolve(et, program);
                        int effectiveBytes = ResolveOperandByteWidth(etOp);
                        if (effectiveBytes < 4)
                            errWithCode($"NW{netNum} (ET): {LocalizationManager.Format("Str.Plc.ErrInvalidWordAddr", et)}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                    }
                }
                ValidateSecondaryFlowPinExpressions(program, node, netNum, errWithCode);
                break;
            }

            case LadderElementKind.CoilRT:
                if (!IsValidDbInstanceAddress(node.Operand, out string rtDbNorm, out string rtErr, out string? rtCode, program))
                    errWithCode($"NW{netNum}: {rtErr}", rtCode);
                else
                    CheckTimerDbType(program, rtDbNorm, "RT", netNum, msg => errWithCode(msg, PlcDiagnosticCodes.OperandInvalidOrAccess));
                break;

            case LadderElementKind.CoilPT:
                if (!IsValidDbInstanceAddress(node.Operand, out string ptDbNorm, out string ptDbErr, out string? ptDbCode, program))
                    errWithCode($"NW{netNum}: {ptDbErr}", ptDbCode);
                else
                    CheckTimerDbType(program, ptDbNorm, "PT", netNum, msg => errWithCode(msg, PlcDiagnosticCodes.OperandInvalidOrAccess));
                if (!IsValidTimeOperand(Pin(PlcPinNames.Pt), out _, out string? coilPtCode, program))
                    errWithCode(LocalizationManager.Format("Str.Plc.ErrInvalidPt", netNum, Pin(PlcPinNames.Pt)), coilPtCode);
                break;

            case LadderElementKind.CounterCTU:
            case LadderElementKind.CounterCTD:
            case LadderElementKind.CounterCTUD:
            {
                CheckDbUnique(program, node.Operand, netNum, seenDbs, errWithCode);
                string pv = Pin(PlcPinNames.Pv);
                if (!IsValidNumericOrAddress(pv, false, out _, out string? pvCode, program))
                    errWithCode(LocalizationManager.Format("Str.Plc.ErrInvalidPv", netNum, pv), pvCode);
                string cv = Pin(PlcPinNames.Cv);
                if (!string.IsNullOrWhiteSpace(cv))
                {
                    if (!IsValidNumericOrAddress(cv, true, out string cvErr, out string? cvCode, program))
                    {
                        errWithCode($"NW{netNum} (CV): {cvErr}", cvCode);
                    }
                    else
                    {
                        PlcDataType counterDt = PlcDataTypeHelper.TryParse(node.DataType, out var parsedDt) &&
                                                !PlcDataTypeHelper.IsFloatingPoint(parsedDt) && parsedDt != PlcDataType.Bool
                            ? parsedDt
                            : PlcDataType.Int;
                        int requiredBytes = PlcDataTypeHelper.ByteSize(counterDt);
                        var cvOp = OperandResolver.Resolve(cv, program);
                        int effectiveBytes = ResolveOperandByteWidth(cvOp);
                        if (requiredBytes > 0 && effectiveBytes < requiredBytes)
                            errWithCode($"NW{netNum} (CV): {LocalizationManager.Format("Str.Plc.ErrInvalidWordAddr", cv)}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                    }
                }
                ValidateSecondaryFlowPinExpressions(program, node, netNum, errWithCode);
                break;
            }

            case LadderElementKind.CmpEqual:
            case LadderElementKind.CmpNotEqual:
            case LadderElementKind.CmpGreaterOrEqual:
            case LadderElementKind.CmpLessOrEqual:
            case LadderElementKind.CmpGreater:
            case LadderElementKind.CmpLess:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In1), false, out string c1Err, out string? c1Code, program)) errWithCode($"NW{netNum} (IN1): {c1Err}", c1Code);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In2), false, out string c2Err, out string? c2Code, program)) errWithCode($"NW{netNum} (IN2): {c2Err}", c2Code);
                break;

            case LadderElementKind.InRange:
            case LadderElementKind.OutRange:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Val), false, out string vErr, out string? vCode, program)) errWithCode($"NW{netNum} (VAL): {vErr}", vCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Min), false, out string mnErr, out string? mnCode, program)) errWithCode($"NW{netNum} (MIN): {mnErr}", mnCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Max), false, out string mxErr, out string? mxCode, program)) errWithCode($"NW{netNum} (MAX): {mxErr}", mxCode);
                break;

            case LadderElementKind.CheckOk:
            case LadderElementKind.CheckNotOk:
                if (!IsValidNumericOrAddress(node.Operand, false, out string okErr, out string? okCode, program)) errWithCode($"NW{netNum}: {okErr}", okCode);
                break;

            case LadderElementKind.VarEqType:
            case LadderElementKind.VarNeType:
            case LadderElementKind.VarEqElemType:
            case LadderElementKind.VarNeElemType:
                if (string.IsNullOrWhiteSpace(Pin(PlcPinNames.Src1))) errWithCode($"NW{netNum} (SRC1): {LocalizationManager.Get("Str.Plc.ErrMissingOperand")}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                else
                {
                    var s1Op = OperandResolver.Resolve(Pin(PlcPinNames.Src1), program);
                    if (!s1Op.IsValid) errWithCode($"NW{netNum} (SRC1): {s1Op.ErrorMessage}", s1Op.DiagnosticCode ?? PlcDiagnosticCodes.OperandInvalidOrAccess);
                }
                if (string.IsNullOrWhiteSpace(Pin(PlcPinNames.Src2))) errWithCode($"NW{netNum} (SRC2): {LocalizationManager.Get("Str.Plc.ErrMissingOperand")}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                else
                {
                    var s2Op = OperandResolver.Resolve(Pin(PlcPinNames.Src2), program);
                    if (!s2Op.IsValid) errWithCode($"NW{netNum} (SRC2): {s2Op.ErrorMessage}", s2Op.DiagnosticCode ?? PlcDiagnosticCodes.OperandInvalidOrAccess);
                }
                break;

            case LadderElementKind.VarIsNull:
            case LadderElementKind.VarNotNull:
            case LadderElementKind.VarIsArray:
                if (string.IsNullOrWhiteSpace(Pin(PlcPinNames.In))) errWithCode($"NW{netNum} (IN): {LocalizationManager.Get("Str.Plc.ErrMissingOperand")}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                break;

            case LadderElementKind.VarEqTypeOfDb:
            case LadderElementKind.VarNeTypeOfDb:
                if (!IsValidDbInstanceAddress(Pin(PlcPinNames.Db), out _, out string vdbErr, out string? vdbCode, program)) errWithCode($"NW{netNum} (DB): {vdbErr}", vdbCode);
                if (string.IsNullOrWhiteSpace(Pin(PlcPinNames.Type))) errWithCode($"NW{netNum} (TYPE): {LocalizationManager.Get("Str.Plc.ErrMissingOperand")}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                break;

            case LadderElementKind.Calculate:
                if (!PlcExpressionEvaluator.TryValidate(node.Expression, out int reqInputs, out string calcErr))
                    errWithCode($"NW{netNum} (CALCULATE): {calcErr}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In1), false, out string ci1Err, out string? ci1Code, program)) errWithCode($"NW{netNum} (IN1): {ci1Err}", ci1Code);
                if (reqInputs >= 2 && !IsValidNumericOrAddress(Pin(PlcPinNames.In2), false, out string ci2Err, out string? ci2Code, program)) errWithCode($"NW{netNum} (IN2): {ci2Err}", ci2Code);
                for (int k = 3; k <= reqInputs; k++)
                {
                    if (!IsValidNumericOrAddress(Pin($"IN{k}"), false, out string exErr, out string? exCode, program))
                        errWithCode($"NW{netNum} (IN{k}): {exErr}", exCode);
                }
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string coErr, out string? coCode, program)) errWithCode($"NW{netNum} (OUT): {coErr}", coCode);
                break;

            case LadderElementKind.MathLimit:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In), false, out string limInErr, out string? limInCode, program)) errWithCode($"NW{netNum} (IN): {limInErr}", limInCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Mn), false, out string limMnErr, out string? limMnCode, program)) errWithCode($"NW{netNum} (MN): {limMnErr}", limMnCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Mx), false, out string limMxErr, out string? limMxCode, program)) errWithCode($"NW{netNum} (MX): {limMxErr}", limMxCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string limOErr, out string? limOCode, program)) errWithCode($"NW{netNum} (OUT): {limOErr}", limOCode);
                break;

            case LadderElementKind.Move:
            {
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In), false, out string mvInErr, out string? mvInCode, program)) errWithCode($"NW{netNum} (IN): {mvInErr}", mvInCode);
                string out1 = !string.IsNullOrWhiteSpace(Pin(PlcPinNames.Out1)) ? Pin(PlcPinNames.Out1) : Pin(PlcPinNames.Out);
                if (!IsValidNumericOrAddress(out1, true, out string mvO1Err, out string? mvO1Code, program)) errWithCode($"NW{netNum} (OUT1): {mvO1Err}", mvO1Code);
                foreach (var kv in node.GetOrderedExtraPins("OUT", 2))
                {
                    if (!IsValidNumericOrAddress(kv.Value.Expression, true, out string mvOkErr, out string? mvOkCode, program))
                        errWithCode($"NW{netNum} ({kv.Key}): {mvOkErr}", mvOkCode);
                }
                break;
            }

            case LadderElementKind.MathInc:
            case LadderElementKind.MathDec:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.InOut), true, out string incErr, out string? incCode, program)) errWithCode($"NW{netNum} (IN/OUT): {incErr}", incCode);
                break;

            case LadderElementKind.RuntimeMeasure:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Mem), true, out string rtMemErr, out string? rtMemCode, program)) errWithCode($"NW{netNum} (MEM): {rtMemErr}", rtMemCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string rtOutErr, out string? rtOutCode, program)) errWithCode($"NW{netNum} (OUT): {rtOutErr}", rtOutCode);
                break;

            case LadderElementKind.NormX:
            case LadderElementKind.ScaleX:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Value), false, out string nxvErr, out string? nxvCode, program)) errWithCode($"NW{netNum} (VALUE): {nxvErr}", nxvCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Min), false, out string nxmnErr, out string? nxmnCode, program)) errWithCode($"NW{netNum} (MIN): {nxmnErr}", nxmnCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Max), false, out string nxmxErr, out string? nxmxCode, program)) errWithCode($"NW{netNum} (MAX): {nxmxErr}", nxmxCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string nxoErr, out string? nxoCode, program)) errWithCode($"NW{netNum} (OUT): {nxoErr}", nxoCode);
                break;

            case LadderElementKind.Label:
                if (string.IsNullOrWhiteSpace(node.Operand))
                    err(LocalizationManager.Format("Str.Plc.ErrEmptyLabel", netNum));
                break;

            case LadderElementKind.Jump:
            case LadderElementKind.JumpNot:
                ValidateJumpTargets([node.Operand], netNum, isUnconditional: node.Kind == LadderElementKind.Jump && !hasConditionBefore, definedLabels, err);
                break;

            case LadderElementKind.JumpList:
            case LadderElementKind.Switch:
            {
                var lbls = (node.Operand ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (lbls.Length == 0)
                    err(LocalizationManager.Format("Str.Plc.ErrEmptyLabel", netNum));
                else
                    ValidateJumpTargets(lbls, netNum, isUnconditional: false, definedLabels, err);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.K), false, out string kErr, out string? kCode, program)) errWithCode($"NW{netNum} (K): {kErr}", kCode);
                break;
            }

            case LadderElementKind.Scatter:
            case LadderElementKind.ScatterBlk:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In), false, out string scInErr, out string? scInCode, program)) errWithCode($"NW{netNum} (IN): {scInErr}", scInCode);
                if (!IsValidBitAddress(Pin(PlcPinNames.Out), false, out string scOutErr, out string? scOutCode, program)) errWithCode($"NW{netNum} (OUT): {scOutErr}", scOutCode);
                break;

            case LadderElementKind.Gather:
            case LadderElementKind.GatherBlk:
                if (!IsValidBitAddress(Pin(PlcPinNames.In), true, out string gaInErr, out string? gaInCode, program)) errWithCode($"NW{netNum} (IN): {gaInErr}", gaInCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string gaOutErr, out string? gaOutCode, program)) errWithCode($"NW{netNum} (OUT): {gaOutErr}", gaOutCode);
                break;

            case LadderElementKind.WordMux:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.K), false, out string muxKErr, out string? muxKCode, program)) errWithCode($"NW{netNum} (K): {muxKErr}", muxKCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In0), false, out string mux0Err, out string? mux0Code, program)) errWithCode($"NW{netNum} (IN0): {mux0Err}", mux0Code);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In1), false, out string mux1Err, out string? mux1Code, program)) errWithCode($"NW{netNum} (IN1): {mux1Err}", mux1Code);
                foreach (var kv in node.GetOrderedExtraPins("IN", 2))
                {
                    if (!IsValidNumericOrAddress(kv.Value.Expression, false, out string meErr, out string? meCode, program))
                        errWithCode($"NW{netNum} ({kv.Key}): {meErr}", meCode);
                }
                if (!string.IsNullOrWhiteSpace(Pin(PlcPinNames.Else)) && !IsValidNumericOrAddress(Pin(PlcPinNames.Else), false, out string muxElseErr, out string? muxElseCode, program))
                    errWithCode($"NW{netNum} (ELSE): {muxElseErr}", muxElseCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out), true, out string muxOErr, out string? muxOCode, program)) errWithCode($"NW{netNum} (OUT): {muxOErr}", muxOCode);
                break;

            case LadderElementKind.WordDemux:
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.K), false, out string dmKErr, out string? dmKCode, program)) errWithCode($"NW{netNum} (K): {dmKErr}", dmKCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.In), false, out string dmInErr, out string? dmInCode, program)) errWithCode($"NW{netNum} (IN): {dmInErr}", dmInCode);
                if (!IsValidNumericOrAddress(Pin(PlcPinNames.Out0), true, out string dmO0Err, out string? dmO0Code, program)) errWithCode($"NW{netNum} (OUT0): {dmO0Err}", dmO0Code);
                if (!string.IsNullOrWhiteSpace(Pin(PlcPinNames.Out1)) && !IsValidNumericOrAddress(Pin(PlcPinNames.Out1), true, out string dmO1Err, out string? dmO1Code, program))
                    errWithCode($"NW{netNum} (OUT1): {dmO1Err}", dmO1Code);
                if (!string.IsNullOrWhiteSpace(Pin(PlcPinNames.Out2)) && !IsValidNumericOrAddress(Pin(PlcPinNames.Out2), true, out string dmO2Err, out string? dmO2Code, program))
                    errWithCode($"NW{netNum} (OUT2): {dmO2Err}", dmO2Code);
                break;

            case LadderElementKind.CallBlock:
            {
                var targetBlk = program.FindBlockByRef(node.Operand);
                if (targetBlk is null || targetBlk.Kind is PlcBlockKind.OB1_Main or PlcBlockKind.OB100_Startup)
                    err(LocalizationManager.Format("Str.Plc.ErrMissingBlock", netNum, node.Operand));
                else if (targetBlk.Kind == PlcBlockKind.FB && !string.IsNullOrWhiteSpace(Pin(PlcPinNames.Db)))
                    CheckDbUnique(program, Pin(PlcPinNames.Db), netNum, seenDbs, errWithCode);
                break;
            }

            case LadderElementKind.CtrlPwm:
            case LadderElementKind.CtrlHsc:
            case LadderElementKind.PidCompact:
            case LadderElementKind.ModbusCommLoad:
            case LadderElementKind.ModbusMaster:
            case LadderElementKind.ModbusTcpClient:
                CheckDbUnique(program, node.Operand, netNum, seenDbs, errWithCode);
                ValidateValuePinsBySchema(program, node, netNum, errWithCode);
                break;

            default:
                ValidateValuePinsBySchema(program, node, netNum, errWithCode);
                if (PlcInstructionCatalog.SupportsMultiInput(node.Kind))
                {
                    foreach (var kv in node.GetOrderedExtraPins("IN", 3))
                    {
                        if (!IsValidNumericOrAddress(kv.Value.Expression, false, out string exErr, out string? exCode, program))
                            errWithCode($"NW{netNum} ({kv.Key}): {exErr}", exCode);
                    }
                }
                break;
        }
    }

    private static void ValidateValuePinsBySchema(
        PlcProgramModel program,
        LadderGraphNode node,
        int netNum,
        Action<string, string?> errWithCode)
    {
        foreach (var pinDef in PlcPinSchema.GetValueParameterPins(node.Kind))
        {
            string val = node.GetPinExpression(pinDef.Name);
            if (string.IsNullOrWhiteSpace(val))
            {
                if (pinDef.IsRequired)
                    errWithCode($"NW{netNum} ({pinDef.Name}): {LocalizationManager.Get("Str.Plc.ErrMissingOperand")}", PlcDiagnosticCodes.OperandInvalidOrAccess);
                continue;
            }

            // Các chân cấu hình chuỗi ghép cặp (ADDR_LEN, DIR_RV, GAINS, L_P, MATCH) không ép kiểm tra toán hạng đơn
            if (pinDef.Name is PlcPinNames.AddrLen or PlcPinNames.DirRv or PlcPinNames.Gains or PlcPinNames.LP or PlcPinNames.Match)
                continue;

            if (!IsValidNumericOrAddress(val, pinDef.MustBeWritable, out string pinErr, out string? pinCode, program))
                errWithCode($"NW{netNum} ({pinDef.Name}): {pinErr}", pinCode);
        }
    }

    private static int ResolveOperandByteWidth(ResolvedOperand op)
    {
        if (op.SliceKind == PlcSliceKind.Byte) return 1;
        if (op.SliceKind == PlcSliceKind.Word) return 2;
        return op.AccessSizeBytes > 0 ? op.AccessSizeBytes : PlcDataTypeHelper.ByteSize(op.InferredType);
    }

    private static void ValidateSecondaryFlowPinExpressions(
        PlcProgramModel program,
        LadderGraphNode node,
        int netNum,
        Action<string, string?> errWithCode)
    {
        string primaryIn = PlcPinSchema.GetPrimaryFlowInputPin(node.Kind);
        var flowInputs = PlcPinSchema.GetBooleanFlowInputPins(node.Kind);
        for (int i = 0; i < flowInputs.Count; i++)
        {
            string pinName = flowInputs[i].Name;
            if (pinName.Equals(primaryIn, StringComparison.OrdinalIgnoreCase))
                continue;

            if (node.Pins.TryGetValue(pinName, out var binding) && !string.IsNullOrWhiteSpace(binding.Expression))
            {
                if (!IsValidBitAddress(binding.Expression, allowInputsAndDb: true, out string pinErr, out string? pinCode, program))
                    errWithCode($"NW{netNum} ({pinName}): {pinErr}", pinCode ?? PlcDiagnosticCodes.OperandInvalidOrAccess);
            }
        }
    }
}
