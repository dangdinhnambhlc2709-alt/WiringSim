using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Schematic;
using WiringSim.Core.Services;

namespace WiringSim.Simulation;

public enum NetlistCheckStatus
{
    EmptySchematic = 0,
    Passed = 1,
    IssuesFound = 2
}

public enum NetlistIssueKind
{
    MissingConnection = 0,
    ExtraConnection = 1,
    UnlinkedSymbol = 2
}

public sealed record NetlistIssueItem(
    NetlistIssueKind Kind,
    string BadgeText,
    string Description,
    string? FromComponentId = null,
    string? FromTerminalId = null,
    string? ToComponentId = null,
    string? ToTerminalId = null,
    string? SchematicSymbolId = null,
    string? SchematicPinAId = null,
    string? SchematicPinBId = null,
    string? WiringWireId = null);

public sealed class NetlistCheckResult
{
    public NetlistCheckStatus Status { get; init; }
    public string SummaryText { get; init; } = string.Empty;
    public int SchematicNetCount { get; init; }
    public int WiringNetCount { get; init; }
    public int MatchedConnectionCount { get; init; }
    public List<NetlistIssueItem> Issues { get; } = new();

    public bool IsPassed => Status == NetlistCheckStatus.Passed && Issues.Count == 0;
}

/// <summary>
/// Bộ đối chiếu Netlist 2 chiều giữa Mạch nguyên lý IEC 60617 và Mạch đi dây thực tế:
/// - Dựng các nút đẳng thế (Equipotential Nets) từ đồ thị dây nguyên lý quy đổi về (LinkedComponentId, LinkedTerminalId).
/// - Dựng các nút đẳng thế từ đồ thị dây dẫn vật lý (chỉ tính dây dẫn &amp; nút T-Junction, KHÔNG xuyên qua tiếp điểm nội bộ).
/// - Phát hiện chính xác: Ký hiệu chưa liên kết, Thiếu dây (Missing), Đấu thừa / Sai dây (Extra / Wrong).
/// </summary>
public static class WiringNetlistChecker
{
    private readonly record struct TerminalKey(string ComponentId, string TerminalId);

    public static NetlistCheckResult Check(
        IReadOnlyList<SchematicSymbol> schematicSymbols,
        IReadOnlyList<SchematicWire> schematicWires,
        IReadOnlyList<ElectricalComponent> wiringComponents,
        IReadOnlyList<WireModel> wiringWires)
    {
        var nonJunctionSymbols = schematicSymbols.Where(s => !s.IsJunction).ToList();
        if (nonJunctionSymbols.Count == 0)
        {
            return new NetlistCheckResult
            {
                Status = NetlistCheckStatus.EmptySchematic,
                SummaryText = LocalizationManager.Get("Str.Sch.Netlist.Empty")
            };
        }

        var result = new NetlistCheckResult();
        var compById = wiringComponents.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);

        string FormatPinLabel(TerminalKey key)
        {
            if (compById.TryGetValue(key.ComponentId, out var c))
                return $"{c.DisplayName} ({key.TerminalId})";
            return $"{key.ComponentId} ({key.TerminalId})";
        }

        // ---------------------------------------------------------------------
        // BƯỚC 1: Kiểm tra các ký hiệu nguyên lý chưa được liên kết thiết bị/chân
        // ---------------------------------------------------------------------
        foreach (var sym in nonJunctionSymbols)
        {
            ElectricalComponent? linked = null;
            if (!string.IsNullOrWhiteSpace(sym.LinkedComponentId))
                compById.TryGetValue(sym.LinkedComponentId!, out linked);

            if (linked is null)
            {
                result.Issues.Add(new NetlistIssueItem(
                    NetlistIssueKind.UnlinkedSymbol,
                    LocalizationManager.Get("Str.Sch.Netlist.BadgeUnlinked"),
                    LocalizationManager.Format("Str.Sch.Netlist.DescUnlinked", sym.CustomTag, sym.SymbolType),
                    SchematicSymbolId: sym.Id));
                continue;
            }

            var missingPin = sym.Pins.FirstOrDefault(p =>
                string.IsNullOrWhiteSpace(p.LinkedTerminalId) || linked.GetTerminal(p.LinkedTerminalId!) is null);
            if (missingPin is not null)
            {
                result.Issues.Add(new NetlistIssueItem(
                    NetlistIssueKind.UnlinkedSymbol,
                    LocalizationManager.Get("Str.Sch.Netlist.BadgeUnlinked"),
                    LocalizationManager.Format("Str.Sch.Netlist.DescUnlinkedPin", linked.DisplayName, missingPin.DefaultLabel),
                    FromComponentId: linked.Id,
                    SchematicSymbolId: sym.Id));
            }
        }

        // ---------------------------------------------------------------------
        // BƯỚC 2: Dựng đồ thị nút đẳng thế (Net) của Mạch nguyên lý
        // ---------------------------------------------------------------------
        var schParent = new Dictionary<SchematicPin, SchematicPin>();
        SchematicPin FindSch(SchematicPin p)
        {
            if (!schParent.TryGetValue(p, out var r) || r == p) { schParent[p] = p; return p; }
            return schParent[p] = FindSch(r);
        }
        void UnionSch(SchematicPin a, SchematicPin b)
        {
            var ra = FindSch(a); var rb = FindSch(b);
            if (ra != rb) schParent[ra] = rb;
        }

        // Map mỗi SchematicPin hợp lệ -> TerminalKey vật lý
        var pinToKey = new Dictionary<SchematicPin, TerminalKey>();
        var firstPinByKey = new Dictionary<TerminalKey, SchematicPin>();
        foreach (var sym in nonJunctionSymbols)
        {
            if (string.IsNullOrWhiteSpace(sym.LinkedComponentId) ||
                !compById.TryGetValue(sym.LinkedComponentId!, out var comp))
                continue;

            foreach (var pin in sym.Pins)
            {
                if (string.IsNullOrWhiteSpace(pin.LinkedTerminalId)) continue;
                var term = comp.GetTerminal(pin.LinkedTerminalId!);
                if (term is null) continue;

                var key = new TerminalKey(comp.Id.ToUpperInvariant(), term.Id.ToUpperInvariant());
                pinToKey[pin] = key;
                // Gộp 2 SchematicPin trỏ về cùng 1 chân vật lý (vd: 2 thanh nguồn L1 của cùng 1 nguồn AC)
                if (firstPinByKey.TryGetValue(key, out var existingPin))
                    UnionSch(existingPin, pin);
                else
                    firstPinByKey[key] = pin;
            }
        }

        foreach (var w in schematicWires)
            UnionSch(w.PinA, w.PinB);

        var schNetGroups = new Dictionary<SchematicPin, HashSet<TerminalKey>>();
        foreach (var kv in pinToKey)
        {
            var root = FindSch(kv.Key);
            if (!schNetGroups.TryGetValue(root, out var set))
            {
                set = new HashSet<TerminalKey>();
                schNetGroups[root] = set;
            }
            set.Add(kv.Value);
        }

        var schematicNets = schNetGroups.Values.Where(s => s.Count >= 2).ToList();
        var keyToSchNet = new Dictionary<TerminalKey, int>();
        for (int i = 0; i < schematicNets.Count; i++)
        {
            foreach (var k in schematicNets[i])
                keyToSchNet[k] = i;
        }

        // ---------------------------------------------------------------------
        // BƯỚC 3: Dựng đồ thị nút đẳng thế (Net) của Mạch đi dây thực tế (CHỈ DÂY VẬT LÝ)
        // ---------------------------------------------------------------------
        var wireParent = new Dictionary<Terminal, Terminal>();
        Terminal FindWire(Terminal t)
        {
            if (!wireParent.TryGetValue(t, out var r) || r == t) { wireParent[t] = t; return t; }
            return wireParent[t] = FindWire(r);
        }
        void UnionWire(Terminal a, Terminal b)
        {
            var ra = FindWire(a); var rb = FindWire(b);
            if (ra != rb) wireParent[ra] = rb;
        }

        foreach (var w in wiringWires)
            UnionWire(w.TerminalA, w.TerminalB);

        var wireNetGroups = new Dictionary<Terminal, HashSet<TerminalKey>>();
        foreach (var comp in wiringComponents)
        {
            if (comp is WireJunctionComponent) continue;
            foreach (var term in comp.Terminals)
            {
                if (!wireParent.ContainsKey(term)) continue;
                var root = FindWire(term);
                if (!wireNetGroups.TryGetValue(root, out var set))
                {
                    set = new HashSet<TerminalKey>();
                    wireNetGroups[root] = set;
                }
                set.Add(new TerminalKey(comp.Id.ToUpperInvariant(), term.Id.ToUpperInvariant()));
            }
        }

        var wiringNets = wireNetGroups.Values.Where(s => s.Count >= 2).ToList();
        var keyToWireNet = new Dictionary<TerminalKey, int>();
        for (int i = 0; i < wiringNets.Count; i++)
        {
            foreach (var k in wiringNets[i])
                keyToWireNet[k] = i;
        }

        // Tra cứu nhanh ID gốc (không uppercase) để gắn vào NetlistIssueItem giúp highlight chuẩn xác
        var canonicalByKey = new Dictionary<TerminalKey, (string CompId, string TermId)>();
        foreach (var comp in wiringComponents)
        {
            if (comp is WireJunctionComponent) continue;
            foreach (var term in comp.Terminals)
                canonicalByKey[new TerminalKey(comp.Id.ToUpperInvariant(), term.Id.ToUpperInvariant())] = (comp.Id, term.Id);
        }

        // ---------------------------------------------------------------------
        // BƯỚC 4: Phát hiện THIẾU DÂY (Có nối trên nguyên lý nhưng bị tách rời trên mạch đi dây)
        // ---------------------------------------------------------------------
        int matchedConnections = 0;

        for (int sIdx = 0; sIdx < schematicNets.Count; sIdx++)
        {
            var schNet = schematicNets[sIdx];
            // Gán nhãn cụm đi dây thực tế cho từng chân trong schNet
            var partitionId = new Dictionary<TerminalKey, int>();
            int nextSingleton = wiringNets.Count + 1;
            foreach (var key in schNet)
            {
                partitionId[key] = keyToWireNet.TryGetValue(key, out int wId) ? wId : nextSingleton++;
            }

            var distinctParts = partitionId.Values.Distinct().ToList();
            if (distinctParts.Count <= 1)
            {
                matchedConnections += schNet.Count - 1;
                continue;
            }

            // Đã đấu được (schNet.Count - distinctParts.Count) liên kết, thiếu (distinctParts.Count - 1) dây
            matchedConnections += schNet.Count - distinctParts.Count;

            // Union-Find cục bộ trên các cụm partition để chỉ báo đúng số dây thiếu tối thiểu không trùng lặp
            var partParent = distinctParts.ToDictionary(x => x, x => x);
            int FindPart(int p) => partParent[p] == p ? p : partParent[p] = FindPart(partParent[p]);

            // Ưu tiên chọn đúng cặp dây SchematicWire trực tiếp nối giữa 2 cụm đang đứt để thông báo dễ hiểu nhất
            foreach (var sw in schematicWires)
            {
                if (!pinToKey.TryGetValue(sw.PinA, out var kA) || !pinToKey.TryGetValue(sw.PinB, out var kB))
                    continue;
                if (!schNet.Contains(kA) || !schNet.Contains(kB))
                    continue;

                int rA = FindPart(partitionId[kA]);
                int rB = FindPart(partitionId[kB]);
                if (rA == rB) continue;

                partParent[rA] = rB;
                var (cA, tA) = canonicalByKey[kA];
                var (cB, tB) = canonicalByKey[kB];
                result.Issues.Add(new NetlistIssueItem(
                    NetlistIssueKind.MissingConnection,
                    LocalizationManager.Get("Str.Sch.Netlist.BadgeMissing"),
                    LocalizationManager.Format("Str.Sch.Netlist.DescMissing", FormatPinLabel(kA), FormatPinLabel(kB)),
                    FromComponentId: cA, FromTerminalId: tA,
                    ToComponentId: cB, ToTerminalId: tB,
                    SchematicSymbolId: sw.PinA.Owner.Id,
                    SchematicPinAId: sw.PinA.Id,
                    SchematicPinBId: sw.PinB.Id));
            }

            // Nếu vẫn còn cụm chưa nối (vd: đi qua nhiều nút JunctionDot trên nguyên lý), nối đại diện theo cặp gần nhất
            var keyList = schNet.ToList();
            for (int i = 0; i < keyList.Count; i++)
            {
                for (int j = i + 1; j < keyList.Count; j++)
                {
                    int rA = FindPart(partitionId[keyList[i]]);
                    int rB = FindPart(partitionId[keyList[j]]);
                    if (rA == rB) continue;

                    partParent[rA] = rB;
                    var (cA, tA) = canonicalByKey[keyList[i]];
                    var (cB, tB) = canonicalByKey[keyList[j]];
                    firstPinByKey.TryGetValue(keyList[i], out var pA);
                    firstPinByKey.TryGetValue(keyList[j], out var pB);
                    result.Issues.Add(new NetlistIssueItem(
                        NetlistIssueKind.MissingConnection,
                        LocalizationManager.Get("Str.Sch.Netlist.BadgeMissing"),
                        LocalizationManager.Format("Str.Sch.Netlist.DescMissing", FormatPinLabel(keyList[i]), FormatPinLabel(keyList[j])),
                        FromComponentId: cA, FromTerminalId: tA,
                        ToComponentId: cB, ToTerminalId: tB,
                        SchematicSymbolId: pA?.Owner.Id,
                        SchematicPinAId: pA?.Id,
                        SchematicPinBId: pB?.Id));
                }
            }
        }

        // ---------------------------------------------------------------------
        // BƯỚC 5: Phát hiện ĐẤU THỪA / SAI DÂY (Có nối bên mạch đi dây nhưng không tồn tại trên nguyên lý)
        // ---------------------------------------------------------------------
        for (int wIdx = 0; wIdx < wiringNets.Count; wIdx++)
        {
            var wireNet = wiringNets[wIdx];
            var schGroupOf = new Dictionary<TerminalKey, int>();
            int nextUnmatched = schematicNets.Count + 1;
            foreach (var key in wireNet)
            {
                schGroupOf[key] = keyToSchNet.TryGetValue(key, out int sId) ? sId : nextUnmatched++;
            }

            var distinctSchGroups = schGroupOf.Values.Distinct().ToList();
            if (distinctSchGroups.Count <= 1) continue;

            var grpParent = distinctSchGroups.ToDictionary(x => x, x => x);
            int FindGrp(int g) => grpParent[g] == g ? g : grpParent[g] = FindGrp(grpParent[g]);

            // Ưu tiên tìm đúng sợi WireModel vật lý nối sai giữa 2 nút nguyên lý khác nhau
            foreach (var w in wiringWires)
            {
                if (w.TerminalA.Owner is WireJunctionComponent || w.TerminalB.Owner is WireJunctionComponent)
                    continue;
                var kA = new TerminalKey(w.TerminalA.Owner.Id.ToUpperInvariant(), w.TerminalA.Id.ToUpperInvariant());
                var kB = new TerminalKey(w.TerminalB.Owner.Id.ToUpperInvariant(), w.TerminalB.Id.ToUpperInvariant());
                if (!wireNet.Contains(kA) || !wireNet.Contains(kB))
                    continue;

                int rA = FindGrp(schGroupOf[kA]);
                int rB = FindGrp(schGroupOf[kB]);
                if (rA == rB) continue;

                grpParent[rA] = rB;
                result.Issues.Add(new NetlistIssueItem(
                    NetlistIssueKind.ExtraConnection,
                    LocalizationManager.Get("Str.Sch.Netlist.BadgeExtra"),
                    LocalizationManager.Format("Str.Sch.Netlist.DescExtra", FormatPinLabel(kA), FormatPinLabel(kB)),
                    FromComponentId: w.TerminalA.Owner.Id, FromTerminalId: w.TerminalA.Id,
                    ToComponentId: w.TerminalB.Owner.Id, ToTerminalId: w.TerminalB.Id,
                    WiringWireId: w.Id));
            }

            // Bắt các dây đấu thừa đi qua nút rẽ nhánh WireJunctionComponent
            var wKeys = wireNet.ToList();
            for (int i = 0; i < wKeys.Count; i++)
            {
                for (int j = i + 1; j < wKeys.Count; j++)
                {
                    int rA = FindGrp(schGroupOf[wKeys[i]]);
                    int rB = FindGrp(schGroupOf[wKeys[j]]);
                    if (rA == rB) continue;

                    grpParent[rA] = rB;
                    var (cA, tA) = canonicalByKey[wKeys[i]];
                    var (cB, tB) = canonicalByKey[wKeys[j]];
                    result.Issues.Add(new NetlistIssueItem(
                        NetlistIssueKind.ExtraConnection,
                        LocalizationManager.Get("Str.Sch.Netlist.BadgeExtra"),
                        LocalizationManager.Format("Str.Sch.Netlist.DescExtra", FormatPinLabel(wKeys[i]), FormatPinLabel(wKeys[j])),
                        FromComponentId: cA, FromTerminalId: tA,
                        ToComponentId: cB, ToTerminalId: tB));
                }
            }
        }

        int missingCnt = result.Issues.Count(i => i.Kind == NetlistIssueKind.MissingConnection);
        int extraCnt = result.Issues.Count(i => i.Kind == NetlistIssueKind.ExtraConnection);
        int unlinkedCnt = result.Issues.Count(i => i.Kind == NetlistIssueKind.UnlinkedSymbol);

        bool ok = result.Issues.Count == 0;
        var finalResult = new NetlistCheckResult
        {
            Status = ok ? NetlistCheckStatus.Passed : NetlistCheckStatus.IssuesFound,
            SchematicNetCount = schematicNets.Count,
            WiringNetCount = wiringNets.Count,
            MatchedConnectionCount = matchedConnections,
            SummaryText = ok
                ? LocalizationManager.Format("Str.Sch.Netlist.Passed", schematicNets.Count, matchedConnections)
                : LocalizationManager.Format("Str.Sch.Netlist.Failed", missingCnt, extraCnt, unlinkedCnt)
        };
        finalResult.Issues.AddRange(result.Issues);
        return finalResult;
    }
}
