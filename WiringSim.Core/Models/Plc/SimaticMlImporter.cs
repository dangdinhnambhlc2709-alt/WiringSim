using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Kết quả nhập dữ liệu từ tệp SimaticML (.xml) và/hoặc bảng PLC Tags (.xlsx / .xml) xuất từ TIA Portal.
/// </summary>
public sealed class SimaticImportResult
{
    public bool Success { get; set; }
    public string ErrorMessage { get; set; } = string.Empty;
    public int ImportedTagCount { get; set; }
    public int ImportedBlockCount { get; set; }
    public int ImportedNetworkCount { get; set; }
    public List<string> ImportedBlockNames { get; } = new();
    public List<string> Warnings { get; } = new();
    public PlcProgramModel Program { get; set; } = new();
}

/// <summary>
/// Bộ phân tích &amp; nhập chương trình SimaticML (.xml: SW.Blocks.OB / FC / FB, SW.Tags.PlcTagTable)
/// và bảng PLC Tags Excel (.xlsx OpenXML thuần không cần thư viện ngoài) từ TIA Portal V15–V21 sang WiringSim.
/// </summary>
public static partial class SimaticMlImporter
{
    [GeneratedRegex(@"^([A-Z]+)(\d+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ExcelCellRefPattern();

    [GeneratedRegex(@"^(?:L?TIME|T)#", RegexOptions.IgnoreCase)]
    private static partial Regex TimeLiteralPrefixPattern();

    /// <summary>
    /// Nhập cùng lúc 1 hoặc nhiều tệp (.xml khối OB/FC/FB, .xml bảng Tag, .xlsx bảng Tag).
    /// Bảng Tag luôn được đọc trước để mọi ký hiệu trong khối Ladder liên kết đầy đủ địa chỉ phần cứng.
    /// </summary>
    public static SimaticImportResult ImportFiles(IEnumerable<string> filePaths, PlcProgramModel? baseProgram = null)
    {
        var result = new SimaticImportResult();
        var paths = filePaths?.Where(p => !string.IsNullOrWhiteSpace(p) && File.Exists(p)).Distinct(StringComparer.OrdinalIgnoreCase).ToList() ?? [];
        if (paths.Count == 0)
        {
            result.ErrorMessage = "Không tìm thấy tệp hợp lệ để nhập.";
            return result;
        }

        // Khởi tạo chương trình đích (giữ nguyên cấu hình/tag cũ nếu có baseProgram)
        var target = baseProgram is not null ? baseProgram.Clone() : new PlcProgramModel
        {
            EnableSystemMemory = true,
            SystemMemoryByte = 1,
            EnableClockMemory = true,
            ClockMemoryByte = 0
        };

        var tagFiles = new List<string>();
        var blockXmlFiles = new List<(string Path, XDocument Doc)>();

        // 1. Phân loại tệp: .xlsx là bảng Tag; .xml kiểm tra xem chứa SW.Tags.PlcTagTable hay SW.Blocks.*
        foreach (string path in paths)
        {
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".xlsx")
            {
                tagFiles.Add(path);
                continue;
            }
            if (ext == ".xml")
            {
                try
                {
                    var doc = XDocument.Load(path);
                    bool hasTagTable = doc.Descendants().Any(e => e.Name.LocalName == "SW.Tags.PlcTagTable" || e.Name.LocalName == "SW.Tags.PlcTag");
                    bool hasBlock = doc.Descendants().Any(e => e.Name.LocalName is "SW.Blocks.OB" or "SW.Blocks.FC" or "SW.Blocks.FB");

                    if (hasTagTable)
                        tagFiles.Add(path);
                    if (hasBlock)
                        blockXmlFiles.Add((path, doc));
                    if (!hasTagTable && !hasBlock)
                        result.Warnings.Add($"Tệp '{Path.GetFileName(path)}': Không tìm thấy khối SW.Blocks.OB/FC/FB hoặc bảng SW.Tags.PlcTagTable.");
                }
                catch (Exception ex)
                {
                    result.Warnings.Add($"Lỗi đọc XML '{Path.GetFileName(path)}': {ex.Message}");
                }
            }
            else
            {
                result.Warnings.Add($"Bỏ qua tệp không hỗ trợ: '{Path.GetFileName(path)}'.");
            }
        }

        // 2. Nhập tất cả bảng Tag trước (.xlsx và .xml)
        foreach (string tagPath in tagFiles)
        {
            try
            {
                List<PlcTagEntry> parsedTags = Path.GetExtension(tagPath).Equals(".xlsx", StringComparison.OrdinalIgnoreCase)
                    ? ParseTagsFromXlsx(tagPath, result.Warnings)
                    : ParseTagsFromSimaticXml(XDocument.Load(tagPath), result.Warnings);

                foreach (var tag in parsedTags)
                {
                    UpsertTag(target, tag);
                    result.ImportedTagCount++;
                }
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"Lỗi nhập bảng Tag '{Path.GetFileName(tagPath)}': {ex.Message}");
            }
        }

        // 3. Nhập từng khối chương trình SimaticML (OB / FC / FB)
        bool replacedMainOb1 = false;
        foreach (var (path, doc) in blockXmlFiles)
        {
            try
            {
                ImportBlocksFromDocument(doc, target, result, ref replacedMainOb1);
            }
            catch (Exception ex)
            {
                result.Warnings.Add($"Lỗi phân tích khối '{Path.GetFileName(path)}': {ex.Message}");
            }
        }

        if (result.ImportedTagCount == 0 && result.ImportedBlockCount == 0)
        {
            result.Success = false;
            result.ErrorMessage = result.Warnings.Count > 0
                ? string.Join(" | ", result.Warnings)
                : "Không trích xuất được khối chương trình hoặc bảng Tag nào từ tệp đã chọn.";
            return result;
        }

        result.Program = target;
        result.Success = true;
        return result;
    }

    /// <summary>
    /// Nhập trực tiếp chuỗi XML SimaticML (phục vụ kiểm thử đơn vị và tích hợp nhanh).
    /// </summary>
    public static SimaticImportResult ImportSimaticXmlString(string xmlContent, PlcProgramModel? baseProgram = null)
    {
        var result = new SimaticImportResult();
        if (string.IsNullOrWhiteSpace(xmlContent))
        {
            result.ErrorMessage = "Nội dung XML rỗng.";
            return result;
        }

        var target = baseProgram is not null ? baseProgram.Clone() : new PlcProgramModel
        {
            EnableSystemMemory = true,
            SystemMemoryByte = 1,
            EnableClockMemory = true,
            ClockMemoryByte = 0
        };

        try
        {
            var doc = XDocument.Parse(xmlContent);
            if (doc.Descendants().Any(e => e.Name.LocalName == "SW.Tags.PlcTagTable" || e.Name.LocalName == "SW.Tags.PlcTag"))
            {
                foreach (var tag in ParseTagsFromSimaticXml(doc, result.Warnings))
                {
                    UpsertTag(target, tag);
                    result.ImportedTagCount++;
                }
            }

            bool replacedOb1 = false;
            if (doc.Descendants().Any(e => e.Name.LocalName is "SW.Blocks.OB" or "SW.Blocks.FC" or "SW.Blocks.FB"))
            {
                ImportBlocksFromDocument(doc, target, result, ref replacedOb1);
            }

            result.Program = target;
            result.Success = result.ImportedBlockCount > 0 || result.ImportedTagCount > 0;
            if (!result.Success)
                result.ErrorMessage = "XML không chứa khối OB/FC/FB hoặc bảng PLC Tags hợp lệ.";
            return result;
        }
        catch (Exception ex)
        {
            result.Success = false;
            result.ErrorMessage = $"XML không hợp lệ: {ex.Message}";
            return result;
        }
    }

    // =========================================================================
    // 1. PARSER BẢNG TAG (.XML SIMATICML & .XLSX EXCEL OPENXML)
    // =========================================================================

    public static List<PlcTagEntry> ParseTagsFromSimaticXml(XDocument doc, List<string> warnings)
    {
        var list = new List<PlcTagEntry>();
        foreach (var tagEl in doc.Descendants().Where(e => e.Name.LocalName == "SW.Tags.PlcTag"))
        {
            var attrList = tagEl.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
            if (attrList is null) continue;

            string name = GetChildText(attrList, "Name");
            string addr = GetChildText(attrList, "LogicalAddress");
            string rawType = GetChildText(attrList, "DataTypeName");
            string comment = ExtractMultilingualText(tagEl, "Comment");

            if (string.IsNullOrWhiteSpace(name) && string.IsNullOrWhiteSpace(addr))
                continue;

            string normAddr = PlcAddressHelper.NormalizeAddress(addr);
            string normType = NormalizeSimaticDataType(rawType);
            list.Add(new PlcTagEntry
            {
                Name = string.IsNullOrWhiteSpace(name) ? normAddr : name.Trim(),
                Address = normAddr,
                DataType = normType,
                Comment = comment,
                Accessible = ParseBoolDefaultTrue(GetChildText(attrList, "ExternalAccessible")),
                Writable = ParseBoolDefaultTrue(GetChildText(attrList, "ExternalWritable")),
                Visible = ParseBoolDefaultTrue(GetChildText(attrList, "ExternalVisible"))
            });
        }
        return list;
    }

    public static List<PlcTagEntry> ParseTagsFromXlsx(string filePath, List<string> warnings)
    {
        var list = new List<PlcTagEntry>();
        using var fs = File.OpenRead(filePath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

        // 1. Đọc bảng chuỗi dùng chung (xl/sharedStrings.xml) nếu có
        var sharedStrings = new List<string>();
        var ssEntry = zip.Entries.FirstOrDefault(e => e.FullName.Equals("xl/sharedStrings.xml", StringComparison.OrdinalIgnoreCase));
        if (ssEntry is not null)
        {
            using var s = ssEntry.Open();
            var ssDoc = XDocument.Load(s);
            foreach (var si in ssDoc.Descendants().Where(e => e.Name.LocalName == "si"))
            {
                string txt = string.Concat(si.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value));
                sharedStrings.Add(txt);
            }
        }

        // 2. Duyệt worksheet đầu tiên có chứa cột Name & Logical Address / Address
        var sheetEntries = zip.Entries
            .Where(e => e.FullName.StartsWith("xl/worksheets/sheet", StringComparison.OrdinalIgnoreCase) &&
                        e.FullName.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.FullName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var sh in sheetEntries)
        {
            using var s = sh.Open();
            var shDoc = XDocument.Load(s);
            var rows = shDoc.Descendants().Where(e => e.Name.LocalName == "row").ToList();
            if (rows.Count < 2) continue;

            // Tìm dòng tiêu đề
            int headerRowIdx = -1;
            int colName = -1, colType = -1, colAddr = -1, colComment = -1;

            for (int r = 0; r < Math.Min(rows.Count, 10); r++)
            {
                var cells = ReadExcelRowCells(rows[r], sharedStrings);
                foreach (var (colIdx, text) in cells)
                {
                    string h = text.Trim().ToLowerInvariant();
                    if (h is "name" or "tag name" or "tên" or "tên biến") colName = colIdx;
                    else if (h is "data type" or "datatype" or "kiểu dữ liệu" or "type") colType = colIdx;
                    else if (h is "logical address" or "address" or "địa chỉ") colAddr = colIdx;
                    else if (h is "comment" or "ghi chú" or "chú thích") colComment = colIdx;
                }

                if (colName >= 0 && colAddr >= 0)
                {
                    headerRowIdx = r;
                    break;
                }
            }

            if (headerRowIdx < 0) continue;

            for (int r = headerRowIdx + 1; r < rows.Count; r++)
            {
                var cells = ReadExcelRowCells(rows[r], sharedStrings);
                cells.TryGetValue(colName, out string? rawName);
                cells.TryGetValue(colAddr, out string? rawAddr);
                string? rawType = colType >= 0 && cells.TryGetValue(colType, out var tVal) ? tVal : "Bool";
                string? rawComment = colComment >= 0 && cells.TryGetValue(colComment, out var cVal) ? cVal : string.Empty;

                if (string.IsNullOrWhiteSpace(rawName) && string.IsNullOrWhiteSpace(rawAddr))
                    continue;

                string normAddr = PlcAddressHelper.NormalizeAddress(rawAddr);
                if (string.IsNullOrWhiteSpace(normAddr)) continue;

                list.Add(new PlcTagEntry
                {
                    Name = string.IsNullOrWhiteSpace(rawName) ? normAddr : rawName.Trim(),
                    Address = normAddr,
                    DataType = NormalizeSimaticDataType(rawType),
                    Comment = (rawComment ?? string.Empty).Trim()
                });
            }

            if (list.Count > 0) break;
        }

        if (list.Count == 0)
            warnings.Add($"Tệp Excel '{Path.GetFileName(filePath)}': Không tìm thấy bảng Tag với cột Name / Logical Address.");

        return list;
    }

    private static Dictionary<int, string> ReadExcelRowCells(XElement row, List<string> sharedStrings)
    {
        var map = new Dictionary<int, string>();
        int autoCol = 0;
        foreach (var c in row.Elements().Where(e => e.Name.LocalName == "c"))
        {
            string? cellRef = c.Attribute("r")?.Value;
            int colIdx = !string.IsNullOrEmpty(cellRef) ? ParseExcelColIndex(cellRef) : autoCol;
            autoCol = colIdx + 1;

            string cellType = c.Attribute("t")?.Value ?? string.Empty;
            string val = string.Empty;
            if (cellType == "s")
            {
                string idxStr = GetChildText(c, "v");
                if (int.TryParse(idxStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ssIdx) &&
                    ssIdx >= 0 && ssIdx < sharedStrings.Count)
                    val = sharedStrings[ssIdx];
            }
            else if (cellType == "inlineStr")
            {
                val = string.Concat(c.Descendants().Where(e => e.Name.LocalName == "t").Select(t => t.Value));
            }
            else
            {
                val = GetChildText(c, "v");
            }

            map[colIdx] = val;
        }
        return map;
    }

    private static int ParseExcelColIndex(string cellRef)
    {
        var m = ExcelCellRefPattern().Match(cellRef.Trim());
        if (!m.Success) return 0;
        string letters = m.Groups[1].Value.ToUpperInvariant();
        int idx = 0;
        foreach (char ch in letters)
            idx = idx * 26 + (ch - 'A' + 1);
        return idx - 1;
    }

    // =========================================================================
    // 2. PARSER KHỐI CHƯƠNG TRÌNH SIMATICML (SW.Blocks.OB / FC / FB)
    // =========================================================================

    private static void ImportBlocksFromDocument(
        XDocument doc,
        PlcProgramModel target,
        SimaticImportResult result,
        ref bool replacedMainOb1)
    {
        var blockElements = doc.Descendants()
            .Where(e => e.Name.LocalName is "SW.Blocks.OB" or "SW.Blocks.FC" or "SW.Blocks.FB")
            .ToList();

        int synthBitCounter = 0;

        foreach (var blkEl in blockElements)
        {
            string kindTag = blkEl.Name.LocalName;
            var attrList = blkEl.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
            string blockName = GetChildText(attrList, "Name");
            int.TryParse(GetChildText(attrList, "Number"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int blockNum);

            if (string.IsNullOrWhiteSpace(blockName))
            {
                blockName = kindTag switch
                {
                    "SW.Blocks.FC" => $"FC{(blockNum > 0 ? blockNum : 1)}",
                    "SW.Blocks.FB" => $"FB{(blockNum > 0 ? blockNum : 1)}",
                    _ => blockNum == 100 ? "Startup" : "Main"
                };
            }

            PlcBlockKind blkKind = kindTag switch
            {
                "SW.Blocks.FC" => PlcBlockKind.FC,
                "SW.Blocks.FB" => PlcBlockKind.FB,
                _ => blockNum == 100 ? PlcBlockKind.OB100_Startup : PlcBlockKind.OB1_Main
            };

            // Trích xuất từng CompileUnit -> LadderNetwork
            var networks = new List<LadderNetwork>();
            var compileUnits = blkEl.Descendants().Where(e => e.Name.LocalName == "SW.Blocks.CompileUnit").ToList();
            int nwIdx = 0;

            foreach (var cu in compileUnits)
            {
                nwIdx++;
                string cuAttrLang = GetChildText(cu.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList"), "ProgrammingLanguage");
                string title = ExtractMultilingualText(cu, "Title");
                if (string.IsNullOrWhiteSpace(title))
                    title = ExtractMultilingualText(cu, "Comment");
                if (string.IsNullOrWhiteSpace(title))
                    title = $"Network {nwIdx}";

                var flgNet = cu.Descendants().FirstOrDefault(e => e.Name.LocalName == "FlgNet");
                if (flgNet is null)
                {
                    if (!string.IsNullOrWhiteSpace(cuAttrLang) && !cuAttrLang.Equals("LAD", StringComparison.OrdinalIgnoreCase))
                        result.Warnings.Add($"{blockName} / Network {nwIdx}: Ngôn ngữ '{cuAttrLang}' chưa hỗ trợ (chỉ hỗ trợ LAD/FBD FlgNet) — đã bỏ qua.");
                    continue;
                }

                var net = ParseFlgNetToNetwork(flgNet, blockName, nwIdx, title, target, result.Warnings, ref synthBitCounter);
                networks.Add(net);
            }

            if (blkKind == PlcBlockKind.OB1_Main)
            {
                if (!replacedMainOb1)
                {
                    target.Networks.Clear();
                    replacedMainOb1 = true;
                }
                target.Networks.AddRange(networks);
            }
            else
            {
                string canonicalName = blkKind switch
                {
                    PlcBlockKind.OB100_Startup => "OB100",
                    PlcBlockKind.FC => blockName.StartsWith("FC", StringComparison.OrdinalIgnoreCase) ? blockName : $"FC{(blockNum > 0 ? blockNum : target.AdditionalBlocks.Count + 1)}",
                    PlcBlockKind.FB => blockName.StartsWith("FB", StringComparison.OrdinalIgnoreCase) ? blockName : $"FB{(blockNum > 0 ? blockNum : target.AdditionalBlocks.Count + 1)}",
                    _ => blockName
                };
                target.AdditionalBlocks.RemoveAll(b => b.Name.Equals(canonicalName, StringComparison.OrdinalIgnoreCase));
                var newBlk = new PlcCodeBlock
                {
                    Name = canonicalName,
                    Kind = blkKind,
                    Comment = blockName
                };
                newBlk.Networks.AddRange(networks);
                target.AdditionalBlocks.Add(newBlk);
            }

            result.ImportedBlockCount++;
            result.ImportedNetworkCount += networks.Count;
            result.ImportedBlockNames.Add(blockName);
        }
    }

    // =========================================================================
    // 3. BỘ DỰNG CÂY LADDER TỪ <Parts> VÀ <Wires> TRONG <FlgNet>
    // =========================================================================

    private sealed class SimaticPartInfo
    {
        public string UId { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public HashSet<string> NegatedPins { get; } = new(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> TemplateValues { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string InstanceName { get; set; } = string.Empty;
        public Dictionary<string, string> BoundOperands { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record FlowEdge(string SrcPartUId, string SrcPin, string DstPartUId, string DstPin);

    private static LadderNetwork ParseFlgNetToNetwork(
        XElement flgNet,
        string blockName,
        int networkNumber,
        string title,
        PlcProgramModel program,
        List<string> warnings,
        ref int synthBitCounter)
    {
        var net = new LadderNetwork { Title = title };

        // 1. Đọc toàn bộ <Access UId="..."> -> biểu thức toán hạng (%I0.0, "START", "T1".ET, T#5s, 100...)
        var accessMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var partsContainer = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Parts");
        if (partsContainer is null) return net;

        foreach (var acc in partsContainer.Elements().Where(e => e.Name.LocalName == "Access"))
        {
            string uid = acc.Attribute("UId")?.Value ?? string.Empty;
            if (string.IsNullOrEmpty(uid)) continue;
            string expr = ParseAccessExpression(acc);
            if (!string.IsNullOrEmpty(expr))
                accessMap[uid] = expr;
        }

        // 2. Đọc toàn bộ <Part Name="..." UId="...">
        var parts = new Dictionary<string, SimaticPartInfo>(StringComparer.OrdinalIgnoreCase);
        var partOrder = new List<string>();
        foreach (var pEl in partsContainer.Elements().Where(e => e.Name.LocalName == "Part"))
        {
            string uid = pEl.Attribute("UId")?.Value ?? string.Empty;
            string pName = pEl.Attribute("Name")?.Value ?? string.Empty;
            if (string.IsNullOrEmpty(uid) || string.IsNullOrEmpty(pName)) continue;

            var info = new SimaticPartInfo { UId = uid, Name = pName };

            if (string.Equals(pEl.Attribute("Negated")?.Value, "true", StringComparison.OrdinalIgnoreCase))
                info.NegatedPins.Add("operand");

            foreach (var neg in pEl.Elements().Where(e => e.Name.LocalName == "Negated"))
            {
                string pin = neg.Attribute("Name")?.Value ?? "operand";
                info.NegatedPins.Add(pin);
            }

            foreach (var tv in pEl.Elements().Where(e => e.Name.LocalName == "TemplateValue"))
            {
                string tvName = tv.Attribute("Name")?.Value ?? string.Empty;
                if (!string.IsNullOrEmpty(tvName))
                    info.TemplateValues[tvName] = tv.Value.Trim();
            }

            var inst = pEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Instance");
            if (inst is not null)
            {
                info.InstanceName = ExtractComponentChain(inst);
            }

            parts[uid] = info;
            partOrder.Add(uid);
        }

        // 3. Đọc toàn bộ <Wires> -> liên kết toán hạng (IdentCon) & liên kết dòng logic (Powerrail / NameCon)
        var powerRailPins = new HashSet<(string PartUId, string Pin)>();
        var incomingEdges = new Dictionary<(string PartUId, string Pin), List<FlowEdge>>();
        var outgoingEdges = new Dictionary<string, List<FlowEdge>>(StringComparer.OrdinalIgnoreCase);

        var wiresContainer = flgNet.Elements().FirstOrDefault(e => e.Name.LocalName == "Wires");
        if (wiresContainer is not null)
        {
            foreach (var wire in wiresContainer.Elements().Where(e => e.Name.LocalName == "Wire"))
            {
                var children = wire.Elements().ToList();
                if (children.Count < 2) continue;

                var first = children[0];
                string firstKind = first.Name.LocalName;

                if (firstKind == "Powerrail")
                {
                    for (int i = 1; i < children.Count; i++)
                    {
                        if (children[i].Name.LocalName != "NameCon") continue;
                        string dstUid = children[i].Attribute("UId")?.Value ?? string.Empty;
                        string dstPin = children[i].Attribute("Name")?.Value ?? string.Empty;
                        if (!string.IsNullOrEmpty(dstUid))
                            powerRailPins.Add((dstUid, dstPin.ToLowerInvariant()));
                    }
                }
                else if (firstKind == "IdentCon")
                {
                    string accUid = first.Attribute("UId")?.Value ?? string.Empty;
                    if (!accessMap.TryGetValue(accUid, out string? operandExpr)) continue;

                    for (int i = 1; i < children.Count; i++)
                    {
                        if (children[i].Name.LocalName != "NameCon") continue;
                        string dstUid = children[i].Attribute("UId")?.Value ?? string.Empty;
                        string dstPin = children[i].Attribute("Name")?.Value ?? string.Empty;
                        if (parts.TryGetValue(dstUid, out var pInfo))
                            pInfo.BoundOperands[dstPin] = operandExpr;
                    }
                }
                else if (firstKind == "NameCon")
                {
                    string srcUid = first.Attribute("UId")?.Value ?? string.Empty;
                    string srcPin = first.Attribute("Name")?.Value ?? string.Empty;

                    for (int i = 1; i < children.Count; i++)
                    {
                        var ch = children[i];
                        if (ch.Name.LocalName == "IdentCon")
                        {
                            // Chân đầu ra ghi trực tiếp ra biến (VD: Move.out1 -> IdentCon, TON.ET -> IdentCon)
                            string accUid = ch.Attribute("UId")?.Value ?? string.Empty;
                            if (accessMap.TryGetValue(accUid, out string? operandExpr) && parts.TryGetValue(srcUid, out var srcInfo))
                                srcInfo.BoundOperands[srcPin] = operandExpr;
                        }
                        else if (ch.Name.LocalName == "NameCon")
                        {
                            string dstUid = ch.Attribute("UId")?.Value ?? string.Empty;
                            string dstPin = ch.Attribute("Name")?.Value ?? string.Empty;
                            if (!parts.ContainsKey(srcUid) || !parts.ContainsKey(dstUid)) continue;

                            var edge = new FlowEdge(srcUid, srcPin.ToLowerInvariant(), dstUid, dstPin.ToLowerInvariant());
                            var key = (dstUid, dstPin.ToLowerInvariant());
                            if (!incomingEdges.TryGetValue(key, out var inList))
                            {
                                inList = new List<FlowEdge>();
                                incomingEdges[key] = inList;
                            }
                            inList.Add(edge);

                            if (!outgoingEdges.TryGetValue(srcUid, out var outList))
                            {
                                outList = new List<FlowEdge>();
                                outgoingEdges[srcUid] = outList;
                            }
                            outList.Add(edge);
                        }
                    }
                }
            }
        }

        // 4. Tạo nút LadderNode theo 2 lượt (Lượt 1: mọi lệnh thường; Lượt 2: RS/SR để luôn tìm thấy nhánh logic đầu vào s1/r1 dù thứ tự Part trong XML ra sao)
        var synthHelperBranches = new List<LadderBranch>();
        var convertedNodes = new Dictionary<string, LadderNode?>(StringComparer.OrdinalIgnoreCase);

        foreach (string uid in partOrder)
        {
            var p = parts[uid];
            if (p.Name.Equals("O", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("RS", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("SR", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("ResetSet", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("SetReset", StringComparison.OrdinalIgnoreCase))
                continue;

            var node = ConvertPartToLadderNode(
                p, blockName, networkNumber, program, warnings,
                powerRailPins, incomingEdges, parts, convertedNodes, synthHelperBranches, ref synthBitCounter);
            convertedNodes[uid] = node;
        }

        foreach (string uid in partOrder)
        {
            var p = parts[uid];
            if (!(p.Name.Equals("RS", StringComparison.OrdinalIgnoreCase) ||
                  p.Name.Equals("SR", StringComparison.OrdinalIgnoreCase) ||
                  p.Name.Equals("ResetSet", StringComparison.OrdinalIgnoreCase) ||
                  p.Name.Equals("SetReset", StringComparison.OrdinalIgnoreCase)))
                continue;

            var node = ConvertPartToLadderNode(
                p, blockName, networkNumber, program, warnings,
                powerRailPins, incomingEdges, parts, convertedNodes, synthHelperBranches, ref synthBitCounter);
            convertedNodes[uid] = node;
        }

        // 5. Xác định các nút cuối chuỗi (Sink parts: không có cạnh dòng logic đi ra tới Part khác)
        var usedAsSecondaryTrigger = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Nếu 1 Part chỉ cấp tín hiệu vào chân phụ (như s1 của RS / r1 của SR) thì nó đã được dựng thành nhánh phụ helper rồi!
        foreach (var kv in incomingEdges)
        {
            string dstUid = kv.Key.PartUId;
            string dstPin = kv.Key.Pin;
            if (!parts.TryGetValue(dstUid, out var dstPart)) continue;
            if ((dstPart.Name.Equals("RS", StringComparison.OrdinalIgnoreCase) && dstPin is "s1" or "s") ||
                (dstPart.Name.Equals("SR", StringComparison.OrdinalIgnoreCase) && dstPin is "r1" or "r"))
            {
                foreach (var e in kv.Value)
                    MarkUpstreamSubgraph(e.SrcPartUId, incomingEdges, parts, usedAsSecondaryTrigger);
            }
        }

        var sinkPartUIds = new List<string>();
        foreach (string uid in partOrder)
        {
            var p = parts[uid];
            if (p.Name.Equals("O", StringComparison.OrdinalIgnoreCase)) continue;
            if (usedAsSecondaryTrigger.Contains(uid)) continue;

            bool hasDownstreamFlow = outgoingEdges.TryGetValue(uid, out var outs) &&
                outs.Any(e => !IsSecondaryTriggerPin(parts.GetValueOrDefault(e.DstPartUId), e.DstPin));

            if (!hasDownstreamFlow && convertedNodes.TryGetValue(uid, out var n) && n is not null)
                sinkPartUIds.Add(uid);
        }

        // Nếu toàn bộ các phần tử tạo thành chuỗi có nhánh song song / đơn chuỗi, dựng cây từ các sink
        var builtChains = new List<List<LadderNode>>();
        foreach (var helper in synthHelperBranches)
        {
            if (helper.Nodes.Count > 0)
                builtChains.Add(helper.Nodes);
        }

        foreach (string sinkUid in sinkPartUIds)
        {
            var chain = BuildChainToPart(sinkUid, parts, convertedNodes, powerRailPins, incomingEdges, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
            if (chain.Count > 0)
                builtChains.Add(chain);
        }

        if (builtChains.Count == 1)
        {
            net.MainBranch.Nodes.AddRange(builtChains[0]);
        }
        else if (builtChains.Count > 1)
        {
            // Gom chung tiền tố nếu nhiều nhánh đầu ra dùng chung điều kiện đầu vào (VD: Fault -> %M10.5 || %Q0.3)
            var merged = MergeParallelChainsWithCommonPrefix(builtChains);
            net.MainBranch.Nodes.AddRange(merged);
        }

        return net;
    }

    private static bool IsSecondaryTriggerPin(SimaticPartInfo? dstPart, string dstPin)
    {
        if (dstPart is null) return false;
        if (dstPart.Name.Equals("RS", StringComparison.OrdinalIgnoreCase) && dstPin is "s1" or "s") return true;
        if (dstPart.Name.Equals("SR", StringComparison.OrdinalIgnoreCase) && dstPin is "r1" or "r") return true;
        return false;
    }

    private static void MarkUpstreamSubgraph(
        string uid,
        Dictionary<(string PartUId, string Pin), List<FlowEdge>> incomingEdges,
        Dictionary<string, SimaticPartInfo> parts,
        HashSet<string> visited)
    {
        if (!visited.Add(uid)) return;
        foreach (var kv in incomingEdges)
        {
            if (!kv.Key.PartUId.Equals(uid, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var e in kv.Value)
                MarkUpstreamSubgraph(e.SrcPartUId, incomingEdges, parts, visited);
        }
    }

    private static List<LadderNode> BuildChainToPart(
        string partUid,
        Dictionary<string, SimaticPartInfo> parts,
        Dictionary<string, LadderNode?> convertedNodes,
        HashSet<(string PartUId, string Pin)> powerRailPins,
        Dictionary<(string PartUId, string Pin), List<FlowEdge>> incomingEdges,
        HashSet<string> recursionGuard)
    {
        if (!recursionGuard.Add(partUid) || !parts.TryGetValue(partUid, out var part))
            return [];

        try
        {
            // 1. Cổng ghép nhánh song song "O" (OR-branch trong SimaticML)
            if (part.Name.Equals("O", StringComparison.OrdinalIgnoreCase))
            {
                var branchInputs = incomingEdges
                    .Where(kv => kv.Key.PartUId.Equals(partUid, StringComparison.OrdinalIgnoreCase))
                    .OrderBy(kv => kv.Key.Pin, StringComparer.OrdinalIgnoreCase)
                    .SelectMany(kv => kv.Value)
                    .ToList();

                var subChains = new List<List<LadderNode>>();
                foreach (var edge in branchInputs)
                {
                    var sub = BuildChainToPart(edge.SrcPartUId, parts, convertedNodes, powerRailPins, incomingEdges, new HashSet<string>(recursionGuard, StringComparer.OrdinalIgnoreCase));
                    if (sub.Count > 0)
                        subChains.Add(sub);
                }

                if (subChains.Count == 0) return [];
                if (subChains.Count == 1) return subChains[0];
                return MergeParallelChainsWithCommonPrefix(subChains);
            }

            // 2. Xác định chân cấp nguồn logic chính của Part (in / en / r / s / cu / cd / pre)
            string primaryPin = GetPrimaryPowerInPin(part);
            var prefix = new List<LadderNode>();

            if (!powerRailPins.Contains((partUid, primaryPin)))
            {
                if (incomingEdges.TryGetValue((partUid, primaryPin), out var edges) && edges.Count > 0)
                {
                    if (edges.Count == 1)
                    {
                        prefix = BuildChainToPart(edges[0].SrcPartUId, parts, convertedNodes, powerRailPins, incomingEdges, recursionGuard);
                    }
                    else
                    {
                        var subChains = edges
                            .Select(e => BuildChainToPart(e.SrcPartUId, parts, convertedNodes, powerRailPins, incomingEdges, new HashSet<string>(recursionGuard, StringComparer.OrdinalIgnoreCase)))
                            .Where(c => c.Count > 0)
                            .ToList();
                        if (subChains.Count > 0)
                            prefix = MergeParallelChainsWithCommonPrefix(subChains);
                    }
                }
            }

            if (convertedNodes.TryGetValue(partUid, out var currentNode) && currentNode is not null)
            {
                // Clone nhẹ nếu cùng 1 nút được chia sẻ qua nhiều nhánh rẽ fan-out để tránh trùng Id trên Visual Tree
                var nodeCopy = currentNode.Clone();
                nodeCopy.Id = Guid.NewGuid().ToString("N")[..10];
                prefix.Add(nodeCopy);
            }

            return prefix;
        }
        finally
        {
            recursionGuard.Remove(partUid);
        }
    }

    private static List<LadderNode> MergeParallelChainsWithCommonPrefix(List<List<LadderNode>> chains)
    {
        if (chains.Count == 0) return [];
        if (chains.Count == 1) return chains[0];

        // Tìm tiền tố chung giống hệt nhau giữa tất cả các nhánh (theo Kind + Address + Param1 + Param2)
        int minLen = chains.Min(c => c.Count);
        int commonLen = 0;
        while (commonLen < minLen)
        {
            var refNode = chains[0][commonLen];
            bool allMatch = true;
            for (int k = 1; k < chains.Count; k++)
            {
                if (!AreStructurallyEquivalent(refNode, chains[k][commonLen]))
                {
                    allMatch = false;
                    break;
                }
            }
            if (!allMatch) break;
            commonLen++;
        }

        var result = new List<LadderNode>();
        for (int i = 0; i < commonLen; i++)
            result.Add(chains[0][i]);

        var branches = new List<LadderBranch>();
        foreach (var ch in chains)
        {
            var tail = ch.Skip(commonLen).ToList();
            if (tail.Count > 0)
                branches.Add(new LadderBranch { Nodes = tail });
        }

        if (branches.Count == 1)
        {
            result.AddRange(branches[0].Nodes);
        }
        else if (branches.Count > 1)
        {
            result.Add(new LadderNode
            {
                Kind = LadderElementKind.ParallelBlock,
                Branches = branches
            });
        }

        return result;
    }

    private static bool AreStructurallyEquivalent(LadderNode a, LadderNode b)
    {
        if (a.Kind != b.Kind ||
            a.Address != b.Address ||
            a.Param1 != b.Param1 ||
            a.Param2 != b.Param2 ||
            a.ExtraParam != b.ExtraParam ||
            a.OutputAddress != b.OutputAddress ||
            a.DataType != b.DataType)
            return false;

        if (a.Kind == LadderElementKind.ParallelBlock)
        {
            if ((a.Branches?.Count ?? 0) != (b.Branches?.Count ?? 0)) return false;
            for (int i = 0; i < (a.Branches?.Count ?? 0); i++)
            {
                var ba = a.Branches![i].Nodes;
                var bb = b.Branches![i].Nodes;
                if (ba.Count != bb.Count) return false;
                for (int j = 0; j < ba.Count; j++)
                    if (!AreStructurallyEquivalent(ba[j], bb[j])) return false;
            }
        }
        return true;
    }

    private static string GetPrimaryPowerInPin(SimaticPartInfo part)
    {
        string n = part.Name.ToUpperInvariant();
        return n switch
        {
            "RS" or "RESETSET" => "r",
            "SR" or "SETRESET" => "s",
            "CTU" or "CTUD" => "cu",
            "CTD" => "cd",
            "MOVE" or "ADD" or "SUB" or "MUL" or "DIV" or "MOD" or "INC" or "DEC" or "ABS" or "MIN" or "MAX" or "LIMIT" or "NORM_X" or "NORMALIZE" or "SCALE_X" or "SCALE" or "CONVERT" => "en",
            "EQ" or "NE" or "GE" or "LE" or "GT" or "LT" or "INRANGE" or "OUTRANGE" => "pre",
            _ => "in"
        };
    }

    private static LadderNode? ConvertPartToLadderNode(
        SimaticPartInfo part,
        string blockName,
        int networkNumber,
        PlcProgramModel program,
        List<string> warnings,
        HashSet<(string PartUId, string Pin)> powerRailPins,
        Dictionary<(string PartUId, string Pin), List<FlowEdge>> incomingEdges,
        Dictionary<string, SimaticPartInfo> allParts,
        Dictionary<string, LadderNode?> convertedNodes,
        List<LadderBranch> synthHelperBranches,
        ref int synthBitCounter)
    {
        string pName = part.Name;
        string pUp = pName.ToUpperInvariant();
        string operand = ResolveOperandToAddressOrSymbol(GetBound(part, "operand"), program);
        bool negatedOperand = part.NegatedPins.Contains("operand");

        switch (pUp)
        {
            case "CONTACT":
                return new LadderNode
                {
                    Kind = negatedOperand ? LadderElementKind.ContactNC : LadderElementKind.ContactNO,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "NOT":
                return new LadderNode { Kind = LadderElementKind.InvertRLO };

            case "COIL":
                return new LadderNode
                {
                    Kind = negatedOperand ? LadderElementKind.CoilNegate : LadderElementKind.CoilOut,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "SCOIL" or "S":
                return new LadderNode
                {
                    Kind = LadderElementKind.CoilSet,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "RCOIL" or "R":
                return new LadderNode
                {
                    Kind = LadderElementKind.CoilReset,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "PCONTACT":
                return new LadderNode
                {
                    Kind = LadderElementKind.EdgePositive,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand,
                    Param1 = ResolveOperandToAddressOrSymbol(GetBound(part, "bit"), program)
                };

            case "NCONTACT":
                return new LadderNode
                {
                    Kind = LadderElementKind.EdgeNegative,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand,
                    Param1 = ResolveOperandToAddressOrSymbol(GetBound(part, "bit"), program)
                };

            case "PBOX" or "P_TRIG":
                return new LadderNode
                {
                    Kind = LadderElementKind.PTrig,
                    Address = ResolveOperandToAddressOrSymbol(GetBound(part, "bit", "operand"), program)
                };

            case "NBOX" or "N_TRIG":
                return new LadderNode
                {
                    Kind = LadderElementKind.NTrig,
                    Address = ResolveOperandToAddressOrSymbol(GetBound(part, "bit", "operand"), program)
                };

            case "PCOIL":
                return new LadderNode
                {
                    Kind = LadderElementKind.CoilEdgePositive,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "NCOIL":
                return new LadderNode
                {
                    Kind = LadderElementKind.CoilEdgeNegative,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand
                };

            case "RS" or "RESETSET":
            {
                string s1Operand = ResolveSecondaryFlipFlopPin(
                    part, "s1", "s", program, powerRailPins, incomingEdges, allParts, convertedNodes, synthHelperBranches, ref synthBitCounter);
                return new LadderNode
                {
                    Kind = LadderElementKind.FlipFlopRS,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand,
                    Param1 = s1Operand
                };
            }

            case "SR" or "SETRESET":
            {
                string r1Operand = ResolveSecondaryFlipFlopPin(
                    part, "r1", "r", program, powerRailPins, incomingEdges, allParts, convertedNodes, synthHelperBranches, ref synthBitCounter);
                return new LadderNode
                {
                    Kind = LadderElementKind.FlipFlopSR,
                    Address = string.IsNullOrEmpty(operand) ? "<???>" : operand,
                    Param1 = r1Operand
                };
            }

            case "TON" or "TOF" or "TP" or "TONR":
            {
                var kind = pUp switch
                {
                    "TOF" => LadderElementKind.TimerTOF,
                    "TP" => LadderElementKind.TimerTP,
                    "TONR" => LadderElementKind.TimerTONR,
                    _ => LadderElementKind.TimerTON
                };
                string instName = string.IsNullOrWhiteSpace(part.InstanceName) ? $"IEC_Timer_{program.Tags.Count + 1}_DB" : part.InstanceName;
                string dbAddr = EnsureInstanceDbTag(program, instName, "IEC_Timer");
                string ptRaw = GetBound(part, "pt");
                string ptNorm = NormalizeTimeLiteral(ptRaw, fallback: "T#1s");
                string etOut = ResolveOperandToAddressOrSymbol(GetBound(part, "et"), program);

                return new LadderNode
                {
                    Kind = kind,
                    Address = dbAddr,
                    SymbolName = instName,
                    Param1 = ptNorm,
                    OutputAddress = etOut
                };
            }

            case "CTU" or "CTD" or "CTUD":
            {
                var kind = pUp switch
                {
                    "CTD" => LadderElementKind.CounterCTD,
                    "CTUD" => LadderElementKind.CounterCTUD,
                    _ => LadderElementKind.CounterCTU
                };
                string instName = string.IsNullOrWhiteSpace(part.InstanceName) ? $"IEC_Counter_{program.Tags.Count + 1}_DB" : part.InstanceName;
                string dbAddr = EnsureInstanceDbTag(program, instName, "IEC_Counter");
                string pvRaw = ResolveOperandToAddressOrSymbol(GetBound(part, "pv"), program);
                string resetPin = ResolveOperandToAddressOrSymbol(GetBound(part, "r", "ld"), program);
                string cvOut = ResolveOperandToAddressOrSymbol(GetBound(part, "cv"), program);

                return new LadderNode
                {
                    Kind = kind,
                    Address = dbAddr,
                    SymbolName = instName,
                    DataType = NormalizeSimaticDataType(part.TemplateValues.GetValueOrDefault("SrcType", "Int")),
                    Param1 = string.IsNullOrEmpty(pvRaw) ? "5" : pvRaw,
                    Param2 = resetPin,
                    OutputAddress = cvOut
                };
            }

            case "EQ" or "NE" or "GE" or "LE" or "GT" or "LT":
            {
                var kind = pUp switch
                {
                    "EQ" => LadderElementKind.CmpEqual,
                    "NE" => LadderElementKind.CmpNotEqual,
                    "GE" => LadderElementKind.CmpGreaterOrEqual,
                    "LE" => LadderElementKind.CmpLessOrEqual,
                    "GT" => LadderElementKind.CmpGreater,
                    _ => LadderElementKind.CmpLess
                };
                string p1 = NormalizeComparatorOperand(GetBound(part, "in1"), program);
                string p2 = NormalizeComparatorOperand(GetBound(part, "in2"), program);
                string dt = InferComparisonDataType(part, p1, p2);
                return new LadderNode
                {
                    Kind = kind,
                    DataType = dt,
                    Param1 = p1,
                    Param2 = p2
                };
            }

            case "INRANGE" or "OUTRANGE":
            {
                string vVal = NormalizeComparatorOperand(GetBound(part, "val"), program);
                string vMin = NormalizeComparatorOperand(GetBound(part, "min"), program);
                string vMax = NormalizeComparatorOperand(GetBound(part, "max"), program);
                string dt = InferComparisonDataType(part, vVal, vMin, vMax);
                return new LadderNode
                {
                    Kind = pUp == "INRANGE" ? LadderElementKind.InRange : LadderElementKind.OutRange,
                    DataType = dt,
                    Param1 = vVal,
                    Param2 = vMin,
                    ExtraParam = vMax
                };
            }

            case "MOVE":
            {
                string inOp = NormalizeComparatorOperand(GetBound(part, "in"), program);
                string out1 = ResolveOperandToAddressOrSymbol(GetBound(part, "out1", "out"), program);
                var node = new LadderNode
                {
                    Kind = LadderElementKind.Move,
                    DataType = NormalizeSimaticDataType(part.TemplateValues.GetValueOrDefault("SrcType", "Int")),
                    Param1 = inOp,
                    OutputAddress = out1
                };
                for (int k = 2; k <= 8; k++)
                {
                    string extraOut = ResolveOperandToAddressOrSymbol(GetBound(part, $"out{k}"), program);
                    if (!string.IsNullOrEmpty(extraOut))
                    {
                        node.ExtraOutputs ??= new List<string>();
                        node.ExtraOutputs.Add(extraOut);
                    }
                }
                return node;
            }

            case "ADD" or "SUB" or "MUL" or "DIV" or "MOD":
            {
                var kind = pUp switch
                {
                    "SUB" => LadderElementKind.MathSub,
                    "MUL" => LadderElementKind.MathMul,
                    "DIV" => LadderElementKind.MathDiv,
                    "MOD" => LadderElementKind.MathMod,
                    _ => LadderElementKind.MathAdd
                };
                string in1 = NormalizeComparatorOperand(GetBound(part, "in1"), program);
                string in2 = NormalizeComparatorOperand(GetBound(part, "in2"), program);
                string outOp = ResolveOperandToAddressOrSymbol(GetBound(part, "out"), program);
                return new LadderNode
                {
                    Kind = kind,
                    DataType = NormalizeSimaticDataType(part.TemplateValues.GetValueOrDefault("SrcType", "Int")),
                    Param1 = in1,
                    Param2 = in2,
                    OutputAddress = outOp
                };
            }

            case "NORM_X" or "NORMALIZE":
                return new LadderNode
                {
                    Kind = LadderElementKind.NormX,
                    DataType = NormalizeSimaticDataType(part.TemplateValues.GetValueOrDefault("SrcType", "Int")),
                    Param1 = NormalizeComparatorOperand(GetBound(part, "value", "val"), program),
                    Param2 = NormalizeComparatorOperand(GetBound(part, "min"), program),
                    ExtraParam = NormalizeComparatorOperand(GetBound(part, "max"), program),
                    OutputAddress = ResolveOperandToAddressOrSymbol(GetBound(part, "out"), program)
                };

            case "SCALE_X" or "SCALE":
                return new LadderNode
                {
                    Kind = LadderElementKind.ScaleX,
                    DataType = NormalizeSimaticDataType(part.TemplateValues.GetValueOrDefault("SrcType", "Real")),
                    Param1 = NormalizeComparatorOperand(GetBound(part, "value", "val"), program),
                    Param2 = NormalizeComparatorOperand(GetBound(part, "min"), program),
                    ExtraParam = NormalizeComparatorOperand(GetBound(part, "max"), program),
                    OutputAddress = ResolveOperandToAddressOrSymbol(GetBound(part, "out"), program)
                };

            default:
                warnings.Add($"{blockName} / Network {networkNumber}: Lệnh '{pName}' chưa được hỗ trợ — đã bỏ qua an toàn.");
                return null;
        }
    }

    private static string ResolveSecondaryFlipFlopPin(
        SimaticPartInfo ffPart,
        string pin1,
        string pin2,
        PlcProgramModel program,
        HashSet<(string PartUId, string Pin)> powerRailPins,
        Dictionary<(string PartUId, string Pin), List<FlowEdge>> incomingEdges,
        Dictionary<string, SimaticPartInfo> allParts,
        Dictionary<string, LadderNode?> convertedNodes,
        List<LadderBranch> synthHelperBranches,
        ref int synthBitCounter)
    {
        // Trường hợp 1: chân s1 / r1 gắn trực tiếp toán hạng (IdentCon)
        string direct = ResolveOperandToAddressOrSymbol(GetBound(ffPart, pin1, pin2), program);
        if (!string.IsNullOrEmpty(direct))
            return direct;

        // Trường hợp 2: chân s1 / r1 được lái bởi cả 1 nhánh logic (tiếp điểm/so sánh/OR...)
        List<FlowEdge>? edges = null;
        if (!incomingEdges.TryGetValue((ffPart.UId, pin1), out edges))
            incomingEdges.TryGetValue((ffPart.UId, pin2), out edges);

        if (edges is null || edges.Count == 0)
            return string.Empty;

        // Nếu chỉ có đúng 1 tiếp điểm thường mở đơn trực tiếp từ Powerrail -> lấy thẳng toán hạng cho gọn đẹp!
        if (edges.Count == 1 &&
            allParts.TryGetValue(edges[0].SrcPartUId, out var srcPart) &&
            srcPart.Name.Equals("Contact", StringComparison.OrdinalIgnoreCase) &&
            !srcPart.NegatedPins.Contains("operand") &&
            powerRailPins.Contains((srcPart.UId, "in")))
        {
            return ResolveOperandToAddressOrSymbol(GetBound(srcPart, "operand"), program);
        }

        // Chuỗi phức tạp -> tổng hợp 1 bit trung gian %M200.x trong nhánh phụ ngay trên khối RS/SR
        int bitIdx = synthBitCounter++;
        string helperAddr = $"%M{200 + bitIdx / 8}.{bitIdx % 8}";
        var subChains = edges
            .Select(e => BuildChainToPart(e.SrcPartUId, allParts, convertedNodes, powerRailPins, incomingEdges, new HashSet<string>(StringComparer.OrdinalIgnoreCase)))
            .Where(c => c.Count > 0)
            .ToList();

        if (subChains.Count > 0)
        {
            var merged = MergeParallelChainsWithCommonPrefix(subChains);
            merged.Add(new LadderNode { Kind = LadderElementKind.CoilOut, Address = helperAddr });
            synthHelperBranches.Add(new LadderBranch { Nodes = merged });
        }

        return helperAddr;
    }

    // =========================================================================
    // 4. TIỆN ÍCH CHUẨN HÓA ĐỊA CHỈ, THỜI GIAN T# VÀ KIỂU DỮ LIỆU
    // =========================================================================

    private static string ParseAccessExpression(XElement accessEl)
    {
        var sym = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Symbol");
        if (sym is not null)
        {
            var comps = sym.Elements().Where(e => e.Name.LocalName == "Component")
                .Select(c => c.Attribute("Name")?.Value?.Trim())
                .Where(n => !string.IsNullOrEmpty(n))
                .ToList();
            if (comps.Count == 1)
                return $"\"{comps[0]}\"";
            if (comps.Count >= 2)
                return $"\"{comps[0]}\".{string.Join(".", comps.Skip(1))}";
        }

        var cnst = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Constant");
        if (cnst is not null)
        {
            string val = GetChildText(cnst, "ConstantValue");
            if (!string.IsNullOrWhiteSpace(val))
                return val.Trim();
            string name = cnst.Attribute("Name")?.Value ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(name))
                return name.Trim();
        }

        var addr = accessEl.Elements().FirstOrDefault(e => e.Name.LocalName == "Address");
        if (addr is not null)
        {
            string area = (addr.Attribute("Area")?.Value ?? string.Empty).ToUpperInvariant();
            string type = (addr.Attribute("Type")?.Value ?? "Bool").ToUpperInvariant();
            int.TryParse(addr.Attribute("BitOffset")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int bitOff);
            string areaLetter = area switch
            {
                "INPUT" or "PERIPHERYINPUT" => "I",
                "OUTPUT" or "PERIPHERYOUTPUT" => "Q",
                "MEMORY" => "M",
                _ => "M"
            };
            if (type == "BOOL")
                return $"%{areaLetter}{bitOff / 8}.{bitOff % 8}";
            if (type is "BYTE" or "SINT" or "USINT")
                return $"%{areaLetter}B{bitOff / 8}";
            if (type is "INT" or "UINT" or "WORD")
                return $"%{areaLetter}W{bitOff / 8}";
            return $"%{areaLetter}D{bitOff / 8}";
        }

        return string.Empty;
    }

    private static string ResolveOperandToAddressOrSymbol(string raw, PlcProgramModel program)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string s = raw.Trim();
        if (PlcAddressHelper.IsAbsoluteAddress(s))
            return PlcAddressHelper.NormalizeAddress(s);

        // Nếu là tên ký hiệu đơn (VD: "START") có trong bảng Tag (và không có đuôi .Q / .ET) -> ánh xạ sang địa chỉ tuyệt đối (%I0.0)
        if (!s.Contains('.'))
        {
            string unquoted = PlcAddressHelper.StripQuotes(s);
            var tag = program.Tags.FirstOrDefault(t => t.Name.Equals(unquoted, StringComparison.OrdinalIgnoreCase));
            if (tag is not null && !string.IsNullOrWhiteSpace(tag.Address))
                return tag.Address;
        }
        return s;
    }

    private static string NormalizeComparatorOperand(string raw, PlcProgramModel program)
    {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        string s = raw.Trim();
        if (TimeLiteralPrefixPattern().IsMatch(s))
            return NormalizeTimeLiteral(s, s);
        return ResolveOperandToAddressOrSymbol(s, program);
    }

    private static string NormalizeTimeLiteral(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw)) return fallback;
        string s = raw.Trim();
        if (s.StartsWith("LTIME#", StringComparison.OrdinalIgnoreCase))
            s = "T#" + s[6..];
        else if (s.StartsWith("TIME#", StringComparison.OrdinalIgnoreCase))
            s = "T#" + s[5..];
        else if (s.StartsWith("t#", StringComparison.Ordinal))
            s = "T#" + s[2..];

        // Kiểm tra parser thời gian chuẩn của WiringSim (hỗ trợ T#5s, T#40s, T#500ms, T#1m30s...)
        if (OperandResolver.TryParseTimeMs(s, out _))
            return s;

        // Nếu là số nguyên mili-giây thuần (VD: "5000") -> đổi thành T#5000ms
        if (long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms) && ms >= 0)
            return ms % 1000 == 0 ? $"T#{ms / 1000}s" : $"T#{ms}ms";

        return s;
    }

    private static string InferComparisonDataType(SimaticPartInfo part, params string[] operands)
    {
        if (part.TemplateValues.TryGetValue("SrcType", out string? srcType) && !string.IsNullOrWhiteSpace(srcType))
            return NormalizeSimaticDataType(srcType);

        foreach (var op in operands)
        {
            if (string.IsNullOrWhiteSpace(op)) continue;
            if (TimeLiteralPrefixPattern().IsMatch(op) || op.EndsWith(".ET", StringComparison.OrdinalIgnoreCase) || op.EndsWith(".PT", StringComparison.OrdinalIgnoreCase))
                return "Time";
            if (op.Contains('.') && double.TryParse(op, NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                return "Real";
        }
        return "Int";
    }

    private static string EnsureInstanceDbTag(PlcProgramModel program, string instanceName, string dbType)
    {
        string cleanName = PlcAddressHelper.StripQuotes(instanceName);
        var existing = program.Tags.FirstOrDefault(t => t.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase));
        if (existing is not null && !string.IsNullOrWhiteSpace(existing.Address))
            return existing.Address;

        int maxDb = 0;
        foreach (var t in program.Tags)
        {
            if (t.Address.StartsWith("%DB", StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(t.Address[3..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int n))
                maxDb = Math.Max(maxDb, n);
        }

        string dbAddr = $"%DB{maxDb + 1}";
        program.Tags.Add(new PlcTagEntry
        {
            Name = cleanName,
            Address = dbAddr,
            DataType = dbType,
            Comment = $"Imported {dbType} instance DB"
        });
        return dbAddr;
    }

    private static void UpsertTag(PlcProgramModel program, PlcTagEntry incoming)
    {
        var byName = !string.IsNullOrWhiteSpace(incoming.Name)
            ? program.Tags.FirstOrDefault(t => t.Name.Equals(incoming.Name, StringComparison.OrdinalIgnoreCase))
            : null;
        if (byName is not null)
        {
            if (!string.IsNullOrWhiteSpace(incoming.Address)) byName.Address = incoming.Address;
            if (!string.IsNullOrWhiteSpace(incoming.DataType)) byName.DataType = incoming.DataType;
            if (!string.IsNullOrWhiteSpace(incoming.Comment)) byName.Comment = incoming.Comment;
            return;
        }

        var byAddr = !string.IsNullOrWhiteSpace(incoming.Address)
            ? program.Tags.FirstOrDefault(t => t.Address.Equals(incoming.Address, StringComparison.OrdinalIgnoreCase))
            : null;
        if (byAddr is not null)
        {
            if (!string.IsNullOrWhiteSpace(incoming.Name)) byAddr.Name = incoming.Name;
            if (!string.IsNullOrWhiteSpace(incoming.DataType)) byAddr.DataType = incoming.DataType;
            if (!string.IsNullOrWhiteSpace(incoming.Comment)) byAddr.Comment = incoming.Comment;
            return;
        }

        program.Tags.Add(incoming);
    }

    private static string NormalizeSimaticDataType(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "Bool";
        string s = raw.Trim().Trim('"');
        if (s.Equals("TON_TIME", StringComparison.OrdinalIgnoreCase) || s.Equals("TOF_TIME", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("TP_TIME", StringComparison.OrdinalIgnoreCase) || s.Equals("TONR_TIME", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("IEC_TIMER", StringComparison.OrdinalIgnoreCase))
            return "IEC_Timer";
        if (s.StartsWith("CTU", StringComparison.OrdinalIgnoreCase) || s.StartsWith("CTD", StringComparison.OrdinalIgnoreCase) ||
            s.Equals("IEC_COUNTER", StringComparison.OrdinalIgnoreCase))
            return "IEC_Counter";

        foreach (var supported in PlcAddressHelper.SupportedDataTypes)
        {
            if (supported.Equals(s, StringComparison.OrdinalIgnoreCase))
                return supported;
        }
        return s.Equals("LTime", StringComparison.OrdinalIgnoreCase) ? "Time" : "Int";
    }

    private static string GetBound(SimaticPartInfo part, params string[] pinNames)
    {
        foreach (string p in pinNames)
        {
            if (part.BoundOperands.TryGetValue(p, out string? v) && !string.IsNullOrWhiteSpace(v))
                return v;
        }
        return string.Empty;
    }

    private static string GetChildText(XElement? parent, string localName)
    {
        if (parent is null) return string.Empty;
        return parent.Elements().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim() ?? string.Empty;
    }

    private static string ExtractComponentChain(XElement parent)
    {
        var comps = parent.Descendants().Where(e => e.Name.LocalName == "Component")
            .Select(c => c.Attribute("Name")?.Value?.Trim())
            .Where(n => !string.IsNullOrEmpty(n))
            .ToList();
        return string.Join(".", comps);
    }

    private static string ExtractMultilingualText(XElement parent, string compositionName)
    {
        var mt = parent.Descendants().FirstOrDefault(e =>
            e.Name.LocalName == "MultilingualText" &&
            string.Equals(e.Attribute("CompositionName")?.Value, compositionName, StringComparison.OrdinalIgnoreCase));
        if (mt is null) return string.Empty;

        var items = mt.Descendants().Where(e => e.Name.LocalName == "MultilingualTextItem").ToList();
        string? fallback = null;
        foreach (var item in items)
        {
            var attrs = item.Elements().FirstOrDefault(e => e.Name.LocalName == "AttributeList");
            string culture = GetChildText(attrs, "Culture");
            string text = GetChildText(attrs, "Text");
            if (string.IsNullOrWhiteSpace(text)) continue;

            if (culture.StartsWith("vi", StringComparison.OrdinalIgnoreCase))
                return text;
            fallback ??= text;
        }
        return fallback ?? string.Empty;
    }

    private static bool ParseBoolDefaultTrue(string raw) =>
        string.IsNullOrWhiteSpace(raw) || !raw.Equals("false", StringComparison.OrdinalIgnoreCase);
}
