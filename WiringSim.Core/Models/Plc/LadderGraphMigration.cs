using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Chuyển đổi và nâng cấp tự động cấu trúc Network v1 (MainBranch / ParallelBlock / Param1..OutputAddress)
/// sang cấu trúc đồ thị có hướng v2.0 (LadderNetworkGraph + Pins chuẩn TIA Portal) để đảm bảo tương thích ngược 100%.
/// </summary>
public static class LadderGraphMigration
{
    public const string CurrentSchemaVersion = "2.0";

    /// <summary>
    /// Đảm bảo toàn bộ Networks trong OB1 và các khối bổ sung (OB100, FC, FB) đều có LadderNetworkGraph hợp lệ.
    /// </summary>
    public static void MigrateProgramToGraph(PlcProgramModel program, bool overwriteExistingGraphs = false)
    {
        if (program is null) return;

        foreach (var net in program.EnumerateAllNetworks())
        {
            MigrateNetworkToGraph(net, overwriteExistingGraphs);
        }

        program.SchemaVersion = CurrentSchemaVersion;
    }

    public static void MigrateNetworkToGraph(LadderNetwork network, bool overwriteExistingGraph = false)
    {
        if (network is null) return;
        if (!overwriteExistingGraph && network.Graph is not null)
        {
            network.MainBranch?.Nodes.Clear();
            return;
        }

        if (network.MainBranch is { Nodes.Count: > 0 })
        {
            network.Graph = ConvertBranchToGraph(network.MainBranch);
            network.MainBranch.Nodes.Clear();
        }
        else
        {
            network.Graph ??= new LadderNetworkGraph();
        }
    }

    /// <summary>
    /// Chuyển đổi cây MainBranch (v1) sang LadderNetworkGraph (v2.0) đồng thời bảo toàn nguyên Id của các LadderNode
    /// để lớp UI hiện tại (Windows WPF &amp; Mobile Avalonia) vẫn đọc LiveNodePowerIn / LiveNodePowerOut / LiveNodeStatusText chính xác.
    /// </summary>
    public static LadderNetworkGraph ConvertBranchToGraph(LadderBranch mainBranch)
    {
        var graph = new LadderNetworkGraph();
        if (mainBranch is null || mainBranch.Nodes.Count == 0)
            return graph;

        int nextRow = 0;
        var usedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var railSources = new List<(string NodeId, string Pin)>
        {
            (LadderNetworkGraph.PowerRailNodeId, PlcPinNames.Out)
        };

        AppendBranchToGraph(mainBranch, graph, railSources, startCol: 0, startRow: 0, ref nextRow, usedIds, hasFollowingNodes: false);
        for (int i = 0; i < graph.Connections.Count; i++)
            graph.Connections[i].Id = $"mc_{i + 1}";
        return graph;
    }

    private static string AllocateUniqueNodeId(string? preferredId, HashSet<string> usedIds)
    {
        string baseId = string.IsNullOrWhiteSpace(preferredId)
            ? $"mn_{usedIds.Count + 1}"
            : preferredId.Trim();

        string candidate = baseId;
        int suffix = 1;
        while (!usedIds.Add(candidate))
            candidate = $"{baseId}_{suffix++}";

        return candidate;
    }

    private static (List<(string NodeId, string Pin)> Outputs, int MaxCol) AppendBranchToGraph(
        LadderBranch branch,
        LadderNetworkGraph graph,
        List<(string NodeId, string Pin)> incomingSources,
        int startCol,
        int startRow,
        ref int nextRow,
        HashSet<string> usedIds,
        bool hasFollowingNodes)
    {
        var currentSources = new List<(string NodeId, string Pin)>(incomingSources);
        int col = startCol;

        for (int nodeIdx = 0; nodeIdx < branch.Nodes.Count; nodeIdx++)
        {
            var legacyNode = branch.Nodes[nodeIdx];
            if (legacyNode.Kind == LadderElementKind.OpenBranchStub)
                continue;
            bool nodeHasFollowing = hasFollowingNodes || (nodeIdx < branch.Nodes.Count - 1);

            if (legacyNode.Kind == LadderElementKind.ParallelBlock)
            {
                var subBranches = legacyNode.Branches;
                if (subBranches is null || subBranches.Count == 0)
                {
                    // Bảo toàn ParallelBlock rỗng bằng 1 nút BranchJunction lỗi để Compiler phát hiện nhánh rỗng
                    var emptyJ = new LadderGraphNode
                    {
                        Id = AllocateUniqueNodeId(legacyNode.Id, usedIds),
                        Kind = LadderElementKind.BranchJunction,
                        Operand = "__EMPTY_PARALLEL__",
                        LayoutRow = startRow,
                        LayoutColumn = col++
                    };
                    graph.Nodes.Add(emptyJ);
                    foreach (var (sId, sPin) in currentSources)
                        graph.AddConnection(sId, sPin, emptyJ.Id, PlcPinNames.In);
                    currentSources = [(emptyJ.Id, PlcPinNames.Out)];
                    continue;
                }

                // Nếu đầu vào đã có nhiều nguồn, đặt điểm tách rõ ràng; nếu không tách trực tiếp từ nguồn hiện tại
                var splitSources = currentSources;
                var mergedOutputs = new List<(string NodeId, string Pin)>();
                int branchMaxCol = col;
                bool hasEmptySub = false;

                for (int bIdx = 0; bIdx < subBranches.Count; bIdx++)
                {
                    int subRow = bIdx == 0 ? startRow : ++nextRow;
                    var sub = subBranches[bIdx];
                    if (sub.Nodes.Count == 0)
                    {
                        hasEmptySub = true;
                        continue;
                    }

                    var (subOuts, subMaxCol) = AppendBranchToGraph(sub, graph, splitSources, col, subRow, ref nextRow, usedIds, nodeHasFollowing);
                    mergedOutputs.AddRange(subOuts);
                    if (subMaxCol > branchMaxCol) branchMaxCol = subMaxCol;
                }

                // Nếu ParallelBlock nằm ở cuối nhánh, không có nhánh con rỗng, và toàn bộ nhánh con đều kết thúc bằng phần tử ngõ ra (VD: Coil, SET_BF, RESET_BF...)
                // thì KHÔNG tạo BranchJunction thừa ở đuôi (tránh làm SET_BF / RESET_BF vi phạm quy tắc phải nằm ngoài cùng bên phải).
                bool allTerminatedByOutput = mergedOutputs.Count > 0 &&
                    mergedOutputs.All(o => graph.FindNode(o.NodeId) is { IsOutputOrAction: true });
                if (!nodeHasFollowing && !hasEmptySub && allTerminatedByOutput)
                {
                    currentSources = mergedOutputs;
                    col = branchMaxCol;
                    continue;
                }

                // Tạo nút BranchJunction mang Id duy nhất (ưu tiên giữ Id gốc của ParallelBlock để tương thích Online Overlay)
                var mergeJunction = new LadderGraphNode
                {
                    Id = AllocateUniqueNodeId(legacyNode.Id, usedIds),
                    Kind = LadderElementKind.BranchJunction,
                    Operand = hasEmptySub ? "__EMPTY_SUBBRANCH__" : string.Empty,
                    LayoutRow = startRow,
                    LayoutColumn = branchMaxCol
                };
                graph.Nodes.Add(mergeJunction);

                if (mergedOutputs.Count == 0)
                {
                    foreach (var (sId, sPin) in splitSources)
                        graph.AddConnection(sId, sPin, mergeJunction.Id, PlcPinNames.In);
                }
                else
                {
                    foreach (var (oId, oPin) in mergedOutputs)
                        graph.AddConnection(oId, oPin, mergeJunction.Id, PlcPinNames.In);
                }

                currentSources = [(mergeJunction.Id, PlcPinNames.Out)];
                col = branchMaxCol + 1;
                continue;
            }

            var gNode = ConvertLegacyNodeToGraphNode(legacyNode, startRow, col++);
            gNode.Id = AllocateUniqueNodeId(gNode.Id, usedIds);
            graph.Nodes.Add(gNode);

            string primaryInPin = PlcPinSchema.GetPrimaryFlowInputPin(gNode.Kind);
            string primaryOutPin = PlcPinSchema.GetPrimaryFlowOutputPin(gNode.Kind);

            foreach (var (sId, sPin) in currentSources)
                graph.AddConnection(sId, sPin, gNode.Id, primaryInPin);

            currentSources = [(gNode.Id, primaryOutPin)];
        }

        return (currentSources, col);
    }

    /// <summary>
    /// Ánh xạ 1 phần tử LadderNode v1 sang LadderGraphNode v2.0 với tên chân Pin chuẩn TIA Portal.
    /// </summary>
    public static LadderGraphNode ConvertLegacyNodeToGraphNode(LadderNode legacy, int layoutRow = 0, int layoutCol = 0)
    {
        var g = new LadderGraphNode
        {
            Id = string.IsNullOrWhiteSpace(legacy.Id) ? Guid.NewGuid().ToString("N")[..8] : legacy.Id,
            Kind = legacy.Kind,
            SymbolName = legacy.SymbolName ?? string.Empty,
            DataType = legacy.DataType ?? string.Empty,
            LayoutRow = layoutRow,
            LayoutColumn = layoutCol
        };

        void Bind(string pinName, string? expr)
        {
            if (!string.IsNullOrWhiteSpace(expr))
                g.SetPin(pinName, expr);
        }

        switch (legacy.Kind)
        {
            case LadderElementKind.ContactNO:
            case LadderElementKind.ContactNC:
            case LadderElementKind.InvertRLO:
            case LadderElementKind.CoilOut:
            case LadderElementKind.CoilNegate:
            case LadderElementKind.CoilSet:
            case LadderElementKind.CoilReset:
            case LadderElementKind.PTrig:
            case LadderElementKind.NTrig:
            case LadderElementKind.RTrig:
            case LadderElementKind.FTrig:
            case LadderElementKind.CoilRT:
            case LadderElementKind.CheckOk:
            case LadderElementKind.CheckNotOk:
            case LadderElementKind.Jump:
            case LadderElementKind.JumpNot:
            case LadderElementKind.Label:
            case LadderElementKind.Return:
            case LadderElementKind.ReTrigr:
            case LadderElementKind.StopCpu:
            case LadderElementKind.EmptyBox:
            case LadderElementKind.BranchJunction:
            case LadderElementKind.OpenBranchStub:
                g.Operand = legacy.Kind == LadderElementKind.OpenBranchStub ? string.Empty : (legacy.Address ?? string.Empty);
                break;

            case LadderElementKind.EdgePositive:
            case LadderElementKind.EdgeNegative:
            case LadderElementKind.CoilEdgePositive:
            case LadderElementKind.CoilEdgeNegative:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.MBit, legacy.Param1);
                break;

            case LadderElementKind.SetBitField:
            case LadderElementKind.ResetBitField:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.N, legacy.Param1);
                break;

            case LadderElementKind.FlipFlopRS:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.S1, legacy.Param1);
                break;

            case LadderElementKind.FlipFlopSR:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.R1, legacy.Param1);
                break;

            case LadderElementKind.TimerTP:
            case LadderElementKind.TimerTON:
            case LadderElementKind.TimerTOF:
            case LadderElementKind.CoilTP:
            case LadderElementKind.CoilTON:
            case LadderElementKind.CoilTOF:
            case LadderElementKind.CoilPT:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pt, legacy.Param1);
                Bind(PlcPinNames.Et, legacy.OutputAddress);
                break;

            case LadderElementKind.TimerTONR:
            case LadderElementKind.CoilTONR:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pt, legacy.Param1);
                Bind(PlcPinNames.R, legacy.Param2);
                Bind(PlcPinNames.Et, legacy.OutputAddress);
                break;

            case LadderElementKind.CounterCTU:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pv, legacy.Param1);
                Bind(PlcPinNames.R, legacy.Param2);
                Bind(PlcPinNames.Cv, legacy.OutputAddress);
                break;

            case LadderElementKind.CounterCTD:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pv, legacy.Param1);
                Bind(PlcPinNames.Ld, legacy.Param2);
                Bind(PlcPinNames.Cv, legacy.OutputAddress);
                break;

            case LadderElementKind.CounterCTUD:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pv, legacy.Param1);
                Bind(PlcPinNames.R, legacy.Param2);
                // Quy ước cũ ở LadderNode: OutputAddress lưu chân đếm xuống CD, ExtraParam lưu chân LD
                Bind(PlcPinNames.Cd, legacy.OutputAddress);
                Bind(PlcPinNames.Ld, legacy.ExtraParam);
                break;

            case LadderElementKind.CmpEqual:
            case LadderElementKind.CmpNotEqual:
            case LadderElementKind.CmpGreaterOrEqual:
            case LadderElementKind.CmpLessOrEqual:
            case LadderElementKind.CmpGreater:
            case LadderElementKind.CmpLess:
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                break;

            case LadderElementKind.InRange:
            case LadderElementKind.OutRange:
                Bind(PlcPinNames.Val, legacy.Param1);
                Bind(PlcPinNames.Min, legacy.Param2);
                Bind(PlcPinNames.Max, legacy.ExtraParam);
                break;

            case LadderElementKind.VarEqType:
            case LadderElementKind.VarNeType:
            case LadderElementKind.VarEqElemType:
            case LadderElementKind.VarNeElemType:
                Bind(PlcPinNames.Src1, legacy.Param1);
                Bind(PlcPinNames.Src2, legacy.Param2);
                break;

            case LadderElementKind.VarIsNull:
            case LadderElementKind.VarNotNull:
            case LadderElementKind.VarIsArray:
                Bind(PlcPinNames.In, legacy.Param1);
                break;

            case LadderElementKind.VarEqTypeOfDb:
            case LadderElementKind.VarNeTypeOfDb:
                Bind(PlcPinNames.Db, legacy.Param1);
                Bind(PlcPinNames.Type, legacy.Param2);
                break;

            case LadderElementKind.Calculate:
                g.Expression = legacy.ExtraParam ?? string.Empty;
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                if (legacy.ExtraInputs is not null)
                {
                    for (int i = 0; i < legacy.ExtraInputs.Count; i++)
                        Bind($"IN{i + 3}", legacy.ExtraInputs[i]);
                }
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.MathAdd:
            case LadderElementKind.MathSub:
            case LadderElementKind.MathMul:
            case LadderElementKind.MathDiv:
            case LadderElementKind.MathMod:
            case LadderElementKind.MathMin:
            case LadderElementKind.MathMax:
            case LadderElementKind.MathExpt:
            case LadderElementKind.WordAnd:
            case LadderElementKind.WordOr:
            case LadderElementKind.WordXor:
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                if (legacy.ExtraInputs is not null)
                {
                    for (int i = 0; i < legacy.ExtraInputs.Count; i++)
                        Bind($"IN{i + 3}", legacy.ExtraInputs[i]);
                }
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.MathLimit:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.Mn, legacy.Param2);
                Bind(PlcPinNames.Mx, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.MathInc:
            case LadderElementKind.MathDec:
                Bind(PlcPinNames.InOut, legacy.OutputAddress);
                break;

            case LadderElementKind.Move:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.Out1, legacy.OutputAddress);
                if (legacy.ExtraOutputs is not null)
                {
                    for (int i = 0; i < legacy.ExtraOutputs.Count; i++)
                        Bind($"OUT{i + 2}", legacy.ExtraOutputs[i]);
                }
                break;

            case LadderElementKind.VariantGet:
            case LadderElementKind.VariantPut:
                Bind(PlcPinNames.Src, legacy.Param1);
                Bind(PlcPinNames.Dst, legacy.OutputAddress);
                break;

            case LadderElementKind.MoveBlk:
            case LadderElementKind.UMoveBlk:
            case LadderElementKind.FillBlk:
            case LadderElementKind.UFillBlk:
            case LadderElementKind.Scatter:
            case LadderElementKind.ScatterBlk:
            case LadderElementKind.Gather:
            case LadderElementKind.GatherBlk:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.Count, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.MoveBlkVariant:
            case LadderElementKind.Serialize:
            case LadderElementKind.Deserialize:
                Bind(PlcPinNames.Src, legacy.Param1);
                Bind(PlcPinNames.Count, legacy.Param2);
                Bind(PlcPinNames.Dest, legacy.OutputAddress);
                break;

            case LadderElementKind.LowerBound:
            case LadderElementKind.UpperBound:
                Bind(PlcPinNames.Arr, legacy.Param1);
                Bind(PlcPinNames.Dim, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.FieldRead:
                Bind(PlcPinNames.Base, legacy.Param1);
                Bind(PlcPinNames.Index, legacy.Param2);
                Bind(PlcPinNames.Value, legacy.OutputAddress);
                break;

            case LadderElementKind.FieldWrite:
                Bind(PlcPinNames.Value, legacy.Param1);
                Bind(PlcPinNames.Index, legacy.Param2);
                Bind(PlcPinNames.Base, legacy.OutputAddress);
                break;

            case LadderElementKind.NormX:
            case LadderElementKind.ScaleX:
                Bind(PlcPinNames.Value, legacy.Param1);
                Bind(PlcPinNames.Min, legacy.Param2);
                Bind(PlcPinNames.Max, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.JumpList:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.K, legacy.Param1);
                break;

            case LadderElementKind.Switch:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.K, legacy.Param1);
                Bind(PlcPinNames.Match, legacy.Param2);
                break;

            case LadderElementKind.EndisPw:
                Bind(PlcPinNames.PwEn, legacy.Param1);
                Bind(PlcPinNames.Ret, legacy.OutputAddress);
                break;

            case LadderElementKind.GetError:
                Bind(PlcPinNames.Error, legacy.OutputAddress);
                break;

            case LadderElementKind.GetErrId:
                Bind(PlcPinNames.Id, legacy.OutputAddress);
                break;

            case LadderElementKind.RuntimeMeasure:
                Bind(PlcPinNames.Mem, legacy.Param1);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.WordSel:
                Bind(PlcPinNames.G, legacy.Address);
                Bind(PlcPinNames.In0, legacy.Param1);
                Bind(PlcPinNames.In1, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.WordMux:
                Bind(PlcPinNames.K, legacy.Address);
                Bind(PlcPinNames.In0, legacy.Param1);
                Bind(PlcPinNames.In1, legacy.Param2);
                if (legacy.ExtraInputs is not null)
                {
                    for (int i = 0; i < legacy.ExtraInputs.Count; i++)
                        Bind($"IN{i + 2}", legacy.ExtraInputs[i]);
                }
                Bind(PlcPinNames.Else, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.WordDemux:
                Bind(PlcPinNames.K, legacy.Address);
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.Out0, legacy.Param2);
                Bind(PlcPinNames.Out1, legacy.ExtraParam);
                Bind(PlcPinNames.Out2, legacy.OutputAddress);
                break;

            case LadderElementKind.ShiftRight:
            case LadderElementKind.ShiftLeft:
            case LadderElementKind.RotateRight:
            case LadderElementKind.RotateLeft:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.N, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.ReadSysTime:
            case LadderElementKind.ReadLocTime:
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.TimeAdd:
            case LadderElementKind.TimeSub:
            case LadderElementKind.TimeDiff:
            case LadderElementKind.StringConcat:
            case LadderElementKind.StringFind:
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.StringLeft:
            case LadderElementKind.StringRight:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.L, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.StringMid:
            case LadderElementKind.StringDelete:
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.L, legacy.Param2);
                Bind(PlcPinNames.P, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.StringInsert:
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                Bind(PlcPinNames.P, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.StringReplace:
                Bind(PlcPinNames.In1, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                Bind(PlcPinNames.LP, legacy.ExtraParam);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                break;

            case LadderElementKind.CallBlock:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Db, legacy.Param1);
                break;

            case LadderElementKind.CtrlPwm:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Pwm, legacy.Param1);
                Bind(PlcPinNames.Enable, legacy.Param2);
                Bind(PlcPinNames.Freq, legacy.ExtraParam);
                Bind(PlcPinNames.Status, legacy.OutputAddress);
                break;

            case LadderElementKind.CtrlHsc:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Hsc, legacy.Param1);
                Bind(PlcPinNames.NewCv, legacy.Param2);
                Bind(PlcPinNames.DirRv, legacy.ExtraParam);
                Bind(PlcPinNames.Status, legacy.OutputAddress);
                break;

            case LadderElementKind.PidCompact:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Setpoint, legacy.Param1);
                Bind(PlcPinNames.Input, legacy.Param2);
                Bind(PlcPinNames.Gains, legacy.ExtraParam);
                Bind(PlcPinNames.Output, legacy.OutputAddress);
                break;

            case LadderElementKind.ModbusCommLoad:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.Port, legacy.Param1);
                Bind(PlcPinNames.Baud, legacy.Param2);
                Bind(PlcPinNames.Parity, legacy.ExtraParam);
                Bind(PlcPinNames.Status, legacy.OutputAddress);
                break;

            case LadderElementKind.ModbusMaster:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.MbAddr, legacy.Param1);
                Bind(PlcPinNames.Mode, legacy.Param2);
                Bind(PlcPinNames.AddrLen, legacy.ExtraParam);
                Bind(PlcPinNames.DataPtr, legacy.OutputAddress);
                break;

            case LadderElementKind.ModbusTcpClient:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.UnitId, legacy.Param1);
                Bind(PlcPinNames.MbMode, legacy.Param2);
                Bind(PlcPinNames.AddrLen, legacy.ExtraParam);
                Bind(PlcPinNames.DataPtr, legacy.OutputAddress);
                break;

            default:
                g.Operand = legacy.Address ?? string.Empty;
                Bind(PlcPinNames.In, legacy.Param1);
                Bind(PlcPinNames.In2, legacy.Param2);
                Bind(PlcPinNames.Out, legacy.OutputAddress);
                if (!string.IsNullOrWhiteSpace(legacy.ExtraParam))
                    g.Expression = legacy.ExtraParam;
                break;
        }

        return g;
    }

    /// <summary>
    /// Chuyển đổi ngược 1 nút đồ thị (v2.0) về LadderNode (v1) phục vụ khả năng tương thích xem lại trên UI cũ trước Giai đoạn 4.
    /// </summary>
    public static LadderNode ConvertGraphNodeToLegacyNode(LadderGraphNode g)
    {
        var n = new LadderNode
        {
            Id = g.Id,
            Kind = g.Kind,
            Address = g.Operand,
            SymbolName = g.SymbolName,
            DataType = g.DataType
        };

        string P(string name) => g.GetPinExpression(name);

        switch (g.Kind)
        {
            case LadderElementKind.BranchJunction:
            case LadderElementKind.OpenBranchStub:
                break;
            case LadderElementKind.EdgePositive:
            case LadderElementKind.EdgeNegative:
            case LadderElementKind.CoilEdgePositive:
            case LadderElementKind.CoilEdgeNegative:
                n.Param1 = P(PlcPinNames.MBit);
                break;
            case LadderElementKind.SetBitField:
            case LadderElementKind.ResetBitField:
                n.Param1 = P(PlcPinNames.N);
                break;
            case LadderElementKind.FlipFlopRS:
                n.Param1 = P(PlcPinNames.S1);
                break;
            case LadderElementKind.FlipFlopSR:
                n.Param1 = P(PlcPinNames.R1);
                break;
            case LadderElementKind.TimerTP:
            case LadderElementKind.TimerTON:
            case LadderElementKind.TimerTOF:
            case LadderElementKind.CoilTP:
            case LadderElementKind.CoilTON:
            case LadderElementKind.CoilTOF:
            case LadderElementKind.CoilPT:
                n.Param1 = P(PlcPinNames.Pt);
                n.OutputAddress = P(PlcPinNames.Et);
                break;
            case LadderElementKind.TimerTONR:
            case LadderElementKind.CoilTONR:
                n.Param1 = P(PlcPinNames.Pt);
                n.Param2 = P(PlcPinNames.R);
                n.OutputAddress = P(PlcPinNames.Et);
                break;
            case LadderElementKind.CounterCTU:
                n.Param1 = P(PlcPinNames.Pv);
                n.Param2 = P(PlcPinNames.R);
                n.OutputAddress = P(PlcPinNames.Cv);
                break;
            case LadderElementKind.CounterCTD:
                n.Param1 = P(PlcPinNames.Pv);
                n.Param2 = P(PlcPinNames.Ld);
                n.OutputAddress = P(PlcPinNames.Cv);
                break;
            case LadderElementKind.CounterCTUD:
                n.Param1 = P(PlcPinNames.Pv);
                n.Param2 = P(PlcPinNames.R);
                n.OutputAddress = P(PlcPinNames.Cd);
                n.ExtraParam = P(PlcPinNames.Ld);
                break;
            case LadderElementKind.CmpEqual:
            case LadderElementKind.CmpNotEqual:
            case LadderElementKind.CmpGreaterOrEqual:
            case LadderElementKind.CmpLessOrEqual:
            case LadderElementKind.CmpGreater:
            case LadderElementKind.CmpLess:
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                break;
            case LadderElementKind.InRange:
            case LadderElementKind.OutRange:
                n.Param1 = P(PlcPinNames.Val);
                n.Param2 = P(PlcPinNames.Min);
                n.ExtraParam = P(PlcPinNames.Max);
                break;
            case LadderElementKind.VarEqType:
            case LadderElementKind.VarNeType:
            case LadderElementKind.VarEqElemType:
            case LadderElementKind.VarNeElemType:
                n.Param1 = P(PlcPinNames.Src1);
                n.Param2 = P(PlcPinNames.Src2);
                break;
            case LadderElementKind.VarIsNull:
            case LadderElementKind.VarNotNull:
            case LadderElementKind.VarIsArray:
                n.Param1 = P(PlcPinNames.In);
                break;
            case LadderElementKind.VarEqTypeOfDb:
            case LadderElementKind.VarNeTypeOfDb:
                n.Param1 = P(PlcPinNames.Db);
                n.Param2 = P(PlcPinNames.Type);
                break;
            case LadderElementKind.Calculate:
                n.ExtraParam = g.Expression;
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                n.OutputAddress = P(PlcPinNames.Out);
                var calcEx = g.GetOrderedExtraPins("IN", 3).Select(kv => kv.Value.Expression).ToList();
                if (calcEx.Count > 0) n.ExtraInputs = calcEx;
                break;
            case LadderElementKind.MathAdd:
            case LadderElementKind.MathSub:
            case LadderElementKind.MathMul:
            case LadderElementKind.MathDiv:
            case LadderElementKind.MathMod:
            case LadderElementKind.MathMin:
            case LadderElementKind.MathMax:
            case LadderElementKind.MathExpt:
            case LadderElementKind.WordAnd:
            case LadderElementKind.WordOr:
            case LadderElementKind.WordXor:
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                n.OutputAddress = P(PlcPinNames.Out);
                var exIn = g.GetOrderedExtraPins("IN", 3).Select(kv => kv.Value.Expression).ToList();
                if (exIn.Count > 0) n.ExtraInputs = exIn;
                break;
            case LadderElementKind.MathLimit:
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.Mn);
                n.ExtraParam = P(PlcPinNames.Mx);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.MathInc:
            case LadderElementKind.MathDec:
                n.OutputAddress = P(PlcPinNames.InOut);
                break;
            case LadderElementKind.Move:
                n.Param1 = P(PlcPinNames.In);
                n.OutputAddress = string.IsNullOrEmpty(P(PlcPinNames.Out1)) ? P(PlcPinNames.Out) : P(PlcPinNames.Out1);
                var exOut = g.GetOrderedExtraPins("OUT", 2).Select(kv => kv.Value.Expression).ToList();
                if (exOut.Count > 0) n.ExtraOutputs = exOut;
                break;
            case LadderElementKind.VariantGet:
            case LadderElementKind.VariantPut:
                n.Param1 = P(PlcPinNames.Src);
                n.OutputAddress = P(PlcPinNames.Dst);
                break;
            case LadderElementKind.MoveBlk:
            case LadderElementKind.UMoveBlk:
            case LadderElementKind.FillBlk:
            case LadderElementKind.UFillBlk:
            case LadderElementKind.Scatter:
            case LadderElementKind.ScatterBlk:
            case LadderElementKind.Gather:
            case LadderElementKind.GatherBlk:
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.Count);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.MoveBlkVariant:
            case LadderElementKind.Serialize:
            case LadderElementKind.Deserialize:
                n.Param1 = P(PlcPinNames.Src);
                n.Param2 = P(PlcPinNames.Count);
                n.OutputAddress = P(PlcPinNames.Dest);
                break;
            case LadderElementKind.LowerBound:
            case LadderElementKind.UpperBound:
                n.Param1 = P(PlcPinNames.Arr);
                n.Param2 = P(PlcPinNames.Dim);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.FieldRead:
                n.Param1 = P(PlcPinNames.Base);
                n.Param2 = P(PlcPinNames.Index);
                n.OutputAddress = P(PlcPinNames.Value);
                break;
            case LadderElementKind.FieldWrite:
                n.Param1 = P(PlcPinNames.Value);
                n.Param2 = P(PlcPinNames.Index);
                n.OutputAddress = P(PlcPinNames.Base);
                break;
            case LadderElementKind.NormX:
            case LadderElementKind.ScaleX:
                n.Param1 = P(PlcPinNames.Value);
                n.Param2 = P(PlcPinNames.Min);
                n.ExtraParam = P(PlcPinNames.Max);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.JumpList:
                n.Param1 = P(PlcPinNames.K);
                break;
            case LadderElementKind.Switch:
                n.Param1 = P(PlcPinNames.K);
                n.Param2 = P(PlcPinNames.Match);
                break;
            case LadderElementKind.EndisPw:
                n.Param1 = P(PlcPinNames.PwEn);
                n.OutputAddress = P(PlcPinNames.Ret);
                break;
            case LadderElementKind.GetError:
                n.OutputAddress = P(PlcPinNames.Error);
                break;
            case LadderElementKind.GetErrId:
                n.OutputAddress = P(PlcPinNames.Id);
                break;
            case LadderElementKind.RuntimeMeasure:
                n.Param1 = P(PlcPinNames.Mem);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.WordSel:
                n.Address = P(PlcPinNames.G);
                n.Param1 = P(PlcPinNames.In0);
                n.Param2 = P(PlcPinNames.In1);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.WordMux:
                n.Address = P(PlcPinNames.K);
                n.Param1 = P(PlcPinNames.In0);
                n.Param2 = P(PlcPinNames.In1);
                var muxEx = g.GetOrderedExtraPins("IN", 2).Select(kv => kv.Value.Expression).ToList();
                if (muxEx.Count > 0) n.ExtraInputs = muxEx;
                n.ExtraParam = P(PlcPinNames.Else);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.WordDemux:
                n.Address = P(PlcPinNames.K);
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.Out0);
                n.ExtraParam = P(PlcPinNames.Out1);
                n.OutputAddress = P(PlcPinNames.Out2);
                break;
            case LadderElementKind.ShiftRight:
            case LadderElementKind.ShiftLeft:
            case LadderElementKind.RotateRight:
            case LadderElementKind.RotateLeft:
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.N);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.ReadSysTime:
            case LadderElementKind.ReadLocTime:
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.TimeAdd:
            case LadderElementKind.TimeSub:
            case LadderElementKind.TimeDiff:
            case LadderElementKind.StringConcat:
            case LadderElementKind.StringFind:
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.StringLeft:
            case LadderElementKind.StringRight:
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.L);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.StringMid:
            case LadderElementKind.StringDelete:
                n.Param1 = P(PlcPinNames.In);
                n.Param2 = P(PlcPinNames.L);
                n.ExtraParam = P(PlcPinNames.P);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.StringInsert:
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                n.ExtraParam = P(PlcPinNames.P);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.StringReplace:
                n.Param1 = P(PlcPinNames.In1);
                n.Param2 = P(PlcPinNames.In2);
                n.ExtraParam = P(PlcPinNames.LP);
                n.OutputAddress = P(PlcPinNames.Out);
                break;
            case LadderElementKind.CallBlock:
                n.Param1 = P(PlcPinNames.Db);
                break;
            case LadderElementKind.CtrlPwm:
                n.Param1 = P(PlcPinNames.Pwm);
                n.Param2 = P(PlcPinNames.Enable);
                n.ExtraParam = P(PlcPinNames.Freq);
                n.OutputAddress = P(PlcPinNames.Status);
                break;
            case LadderElementKind.CtrlHsc:
                n.Param1 = P(PlcPinNames.Hsc);
                n.Param2 = P(PlcPinNames.NewCv);
                n.ExtraParam = P(PlcPinNames.DirRv);
                n.OutputAddress = P(PlcPinNames.Status);
                break;
            case LadderElementKind.PidCompact:
                n.Param1 = P(PlcPinNames.Setpoint);
                n.Param2 = P(PlcPinNames.Input);
                n.ExtraParam = P(PlcPinNames.Gains);
                n.OutputAddress = P(PlcPinNames.Output);
                break;
            case LadderElementKind.ModbusCommLoad:
                n.Param1 = P(PlcPinNames.Port);
                n.Param2 = P(PlcPinNames.Baud);
                n.ExtraParam = P(PlcPinNames.Parity);
                n.OutputAddress = P(PlcPinNames.Status);
                break;
            case LadderElementKind.ModbusMaster:
                n.Param1 = P(PlcPinNames.MbAddr);
                n.Param2 = P(PlcPinNames.Mode);
                n.ExtraParam = P(PlcPinNames.AddrLen);
                n.OutputAddress = P(PlcPinNames.DataPtr);
                break;
            case LadderElementKind.ModbusTcpClient:
                n.Param1 = P(PlcPinNames.UnitId);
                n.Param2 = P(PlcPinNames.MbMode);
                n.ExtraParam = P(PlcPinNames.AddrLen);
                n.OutputAddress = P(PlcPinNames.DataPtr);
                break;
            default:
                if (!string.IsNullOrEmpty(P(PlcPinNames.In))) n.Param1 = P(PlcPinNames.In);
                else if (!string.IsNullOrEmpty(P(PlcPinNames.In1))) n.Param1 = P(PlcPinNames.In1);
                if (!string.IsNullOrEmpty(P(PlcPinNames.In2))) n.Param2 = P(PlcPinNames.In2);
                if (!string.IsNullOrEmpty(P(PlcPinNames.Out))) n.OutputAddress = P(PlcPinNames.Out);
                if (!string.IsNullOrEmpty(g.Expression)) n.ExtraParam = g.Expression;
                break;
        }

        return n;
    }
}
