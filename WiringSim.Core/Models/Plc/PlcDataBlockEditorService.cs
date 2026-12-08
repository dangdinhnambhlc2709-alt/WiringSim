using System.Globalization;
using System.Text.RegularExpressions;
using WiringSim.Core.Services;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Kết quả xác thực thao tác trên Data Block hoặc Field trong trình soạn thảo DB (FEAT-002).
/// </summary>
public sealed record PlcDbValidationResult(bool IsValid, string? ErrorKey, string? ErrorMessage);

/// <summary>
/// Một dòng bố cục địa chỉ (ByteOffset / BitOffset / SizeBytes) của trường trong Non-optimized DB.
/// </summary>
public sealed record PlcDbFieldLayoutRow(
    int FieldIndex,
    string FieldName,
    string DataType,
    int ByteOffset,
    int BitOffset,
    int SizeBytes,
    bool IsManualOverride,
    bool IsOutOfRange,
    bool HasOverlap);

/// <summary>
/// Một vị trí tham chiếu tới Data Block hoặc Field (Network / Watch / Force / Tag).
/// </summary>
public sealed record PlcDbUsageReference(
    string LocationKind,
    int NetworkNumber,
    string? NodeId,
    string Expression,
    bool IsAbsoluteOffset);

/// <summary>
/// Mô tả chỉ-đọc của một Instance DB đã hợp nhất từ <see cref="PlcProgramModel.DataBlocks"/>
/// và nguồn legacy <see cref="PlcProgramModel.GetAllDataBlocks"/> (tinh chỉnh R1).
/// </summary>
public sealed record PlcReadOnlyInstanceDbInfo(
    int DbNumber,
    string Name,
    string DataType,
    string? OwnerBlockRef,
    IReadOnlyList<PlcDbMemberDescriptor> Members);

/// <summary>
/// Một mục gợi ý toán hạng biểu tượng dạng <c>"DbName".FieldName</c> cho Autocomplete WPF và Quick Chips Avalonia (R4).
/// </summary>
public sealed record PlcDbMemberSuggestion(
    int DbNumber,
    string DbName,
    string FieldName,
    string DataType,
    string SymbolicOperand);

/// <summary>
/// Dịch vụ lõi thuần Core (cold-path, không trạng thái tĩnh, không tham chiếu UI) dùng chung 100%
/// giữa WPF và Avalonia cho trình soạn thảo Data Block (FEAT-002).
/// </summary>
public static partial class PlcDataBlockEditorService
{
    private const int MaxS7StringLength = 254;

    [GeneratedRegex(@"^%?(?:DB)(?<num>\d+)(?<rest>.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex DbPrefixRegex();

    [GeneratedRegex(@"^\.DB(?<kind>X|B|W|D)\d+(?:\.[0-7])?(?::P)?$", RegexOptions.IgnoreCase)]
    private static partial Regex DbAbsoluteOffsetSuffixRegex();

    [GeneratedRegex(@"^(?:DTL#)?(?<y>\d{4})-(?<mo>\d{1,2})-(?<d>\d{1,2})[- T](?<h>\d{1,2}):(?<mi>\d{1,2}):(?<s>\d{1,2})(?:\.(?<ns>\d{1,9}))?$", RegexOptions.IgnoreCase)]
    private static partial Regex DtlLiteralRegex();

    private static PlcDbValidationResult Ok() => new(true, null, null);

    private static PlcDbValidationResult Fail(string key, params object[] args)
    {
        string msg = args.Length > 0
            ? LocalizationManager.Format(key, args)
            : LocalizationManager.Get(key);
        return new PlcDbValidationResult(false, key, msg);
    }

    private static bool IsValidIdentifier(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return false;
        if (raw.Length != raw.Trim().Length) return false;
        char first = raw[0];
        if (!(char.IsLetter(first) || first == '_')) return false;
        for (int i = 1; i < raw.Length; i++)
        {
            char c = raw[i];
            if (!(char.IsLetterOrDigit(c) || c == '_'))
                return false;
        }
        return true;
    }

    private static HashSet<int> CollectUsedDbNumbers(PlcProgramModel program, PlcDataBlock? excludeDb = null)
    {
        var used = new HashSet<int>();

        for (int i = 0; i < program.DataBlocks.Count; i++)
        {
            var db = program.DataBlocks[i];
            if (ReferenceEquals(db, excludeDb)) continue;
            if (db.Number > 0) used.Add(db.Number);
        }

        foreach (var tag in program.Tags)
        {
            string a = PlcProgramModel.NormalizeAddress(tag.Address);
            if (TryExtractDbNumber(a, out int num) && !a.Contains('.'))
            {
                if (excludeDb is not null && num == excludeDb.Number) continue;
                used.Add(num);
            }
        }

        void ScanBranch(LadderBranch branch)
        {
            foreach (var n in branch.Nodes)
            {
                if (n.Kind == LadderElementKind.ParallelBlock && n.Branches is not null)
                {
                    foreach (var sub in n.Branches) ScanBranch(sub);
                }
                else if (n.RequiresCallOptions)
                {
                    string a = PlcProgramModel.NormalizeAddress(n.Address);
                    if (TryExtractDbNumber(a, out int num) && !a.Contains('.'))
                    {
                        if (excludeDb is not null && num == excludeDb.Number) continue;
                        used.Add(num);
                    }
                }
            }
        }

        void ScanGraph(LadderNetworkGraph? graph)
        {
            if (graph is null) return;
            foreach (var gn in graph.Nodes)
            {
                if (!gn.RequiresInstanceDb) continue;
                string a = PlcProgramModel.NormalizeAddress(gn.Operand);
                if (TryExtractDbNumber(a, out int num) && !a.Contains('.'))
                {
                    if (excludeDb is not null && num == excludeDb.Number) continue;
                    used.Add(num);
                }
            }
        }

        foreach (var net in program.EnumerateAllNetworks())
        {
            if (net.MainBranch is not null) ScanBranch(net.MainBranch);
            ScanGraph(net.Graph);
        }

        return used;
    }

    private static bool TryExtractDbNumber(string normalizedOrRaw, out int dbNumber)
    {
        dbNumber = 0;
        if (string.IsNullOrWhiteSpace(normalizedOrRaw)) return false;
        var m = DbPrefixRegex().Match(normalizedOrRaw.Trim());
        if (!m.Success) return false;
        string rest = m.Groups["rest"].Value;
        if (rest.Length > 0 && rest[0] != '.' && rest[0] != ':')
            return false;
        return int.TryParse(m.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out dbNumber) && dbNumber > 0;
    }

    public static bool TryAllocateNextGlobalDbNumber(PlcProgramModel program, out int dbNumber)
    {
        ArgumentNullException.ThrowIfNull(program);
        int next = program.AllocateNextDbNumber();
        if (next >= 1 && next <= OperandResolver.MaxDbCount)
        {
            dbNumber = next;
            return true;
        }
        dbNumber = 0;
        return false;
    }

    public static string SuggestNextGlobalDbName(PlcProgramModel program, int? preferredNumber = null)
    {
        ArgumentNullException.ThrowIfNull(program);
        var existing = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < program.DataBlocks.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(program.DataBlocks[i].Name))
                existing.Add(PlcAddressHelper.StripQuotes(program.DataBlocks[i].Name));
        }

        for (int i = 0; i < program.Tags.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(program.Tags[i].Name))
                existing.Add(PlcAddressHelper.StripQuotes(program.Tags[i].Name));
        }

        var sysTags = program.GetSystemAndClockTagsCached();
        for (int i = 0; i < sysTags.Count; i++)
            existing.Add(sysTags[i].Name);

        var allDbs = program.GetAllDataBlocks();
        for (int i = 0; i < allDbs.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(allDbs[i].Name))
                existing.Add(PlcAddressHelper.StripQuotes(allDbs[i].Name));
        }

        if (preferredNumber is >= 1)
        {
            string preferred = $"Data_block_{preferredNumber.Value}";
            if (!existing.Contains(preferred))
                return preferred;
        }

        int idx = 1;
        while (existing.Contains($"Data_block_{idx}"))
            idx++;
        return $"Data_block_{idx}";
    }

    public static PlcDbValidationResult ValidateDataBlock(
        PlcProgramModel program,
        int dbNumber,
        string name,
        PlcDataBlock? editingDb = null)
    {
        ArgumentNullException.ThrowIfNull(program);

        if (dbNumber < 1 || dbNumber > OperandResolver.MaxDbCount)
            return Fail("Str.Plc.DbErrNumberRange", 1, OperandResolver.MaxDbCount);

        var usedNums = CollectUsedDbNumbers(program, editingDb);
        if (usedNums.Contains(dbNumber))
            return Fail("Str.Plc.DbErrNumberDuplicate", dbNumber);

        string cleanName = PlcAddressHelper.StripQuotes(name ?? string.Empty).Trim();
        if (!IsValidIdentifier(cleanName) || (name is not null && (name.Contains('.') || name.Contains('"'))))
            return Fail("Str.Plc.DbErrInvalidName", name ?? string.Empty);

        // Trùng tên với DB khác trong DataBlocks
        for (int i = 0; i < program.DataBlocks.Count; i++)
        {
            var other = program.DataBlocks[i];
            if (ReferenceEquals(other, editingDb)) continue;
            if (other.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase))
                return Fail("Str.Plc.DbErrNameDuplicate", cleanName);
        }

        // Trùng tên với PLC Tags (loại trừ chính tag đại diện cho editingDb nếu có)
        string? editingAddr = editingDb is not null ? $"%DB{editingDb.Number}" : null;
        for (int i = 0; i < program.Tags.Count; i++)
        {
            var tag = program.Tags[i];
            if (editingAddr is not null &&
                PlcProgramModel.NormalizeAddress(tag.Address).Equals(editingAddr, StringComparison.OrdinalIgnoreCase))
                continue;
            if (tag.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase))
                return Fail("Str.Plc.DbErrNameDuplicate", cleanName);
        }

        // Trùng tên với System & Clock Memory tags
        var sysTags = program.GetSystemAndClockTagsCached();
        for (int i = 0; i < sysTags.Count; i++)
        {
            if (sysTags[i].Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase))
                return Fail("Str.Plc.DbErrNameDuplicate", cleanName);
        }

        // Trùng tên với Instance DB legacy trên Networks
        var instDbs = GetReadOnlyInstanceDataBlocks(program);
        for (int i = 0; i < instDbs.Count; i++)
        {
            if (editingDb is not null && instDbs[i].DbNumber == editingDb.Number) continue;
            if (instDbs[i].Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase))
                return Fail("Str.Plc.DbErrNameDuplicate", cleanName);
        }

        return Ok();
    }

    public static PlcDbValidationResult ValidateInitialValue(string dataType, string initialValue)
    {
        if (!PlcDataTypeHelper.TryParse(dataType, out var dt))
            return Fail("Str.Plc.DbErrInvalidDataType", dataType ?? string.Empty);

        if (string.IsNullOrWhiteSpace(initialValue))
            return Ok();

        string raw = initialValue.Trim();

        if (dt == PlcDataType.Bool)
        {
            if (raw.Equals("TRUE", StringComparison.OrdinalIgnoreCase) ||
                raw.Equals("FALSE", StringComparison.OrdinalIgnoreCase) ||
                raw == "1" || raw == "0")
                return Ok();
            return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
        }

        if (dt == PlcDataType.String)
        {
            string unquoted = raw;
            if (unquoted.Length >= 2 &&
                ((unquoted[0] == '\'' && unquoted[^1] == '\'') ||
                 (unquoted[0] == '"' && unquoted[^1] == '"')))
            {
                unquoted = unquoted[1..^1];
            }
            if (unquoted.Length > MaxS7StringLength)
                return Fail("Str.Plc.DbErrStringTooLong", MaxS7StringLength);
            return Ok();
        }

        if (dt == PlcDataType.Char)
        {
            if (raw.Length == 1) return Ok();
            if (raw.Length == 3 && raw[0] == '\'' && raw[2] == '\'') return Ok();
            if (byte.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)) return Ok();
            return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
        }

        if (dt == PlcDataType.Time)
        {
            if (OperandResolver.TryParseTimeMs(raw, out _))
                return Ok();
            if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out _))
                return Ok();
            return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
        }

        if (dt == PlcDataType.DTL)
        {
            var m = DtlLiteralRegex().Match(raw);
            if (!m.Success)
                return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);

            int y = int.Parse(m.Groups["y"].Value, CultureInfo.InvariantCulture);
            int mo = int.Parse(m.Groups["mo"].Value, CultureInfo.InvariantCulture);
            int d = int.Parse(m.Groups["d"].Value, CultureInfo.InvariantCulture);
            int h = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
            int mi = int.Parse(m.Groups["mi"].Value, CultureInfo.InvariantCulture);
            int s = int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture);

            if (y < 1970 || y > 2262 || mo < 1 || mo > 12 || h > 23 || mi > 59 || s > 59)
                return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);

            if (d < 1 || d > DateTime.DaysInMonth(y, mo))
                return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);

            return Ok();
        }

        if (PlcDataTypeHelper.IsFloatingPoint(dt))
        {
            double dVal;
            if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out dVal))
            {
                if (double.IsNaN(dVal) || double.IsInfinity(dVal))
                    return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
                if (dt == PlcDataType.Real && Math.Abs(dVal) > float.MaxValue)
                    return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
                return Ok();
            }

            if (OperandResolver.TryParseLiteral(raw, out var litFloat) &&
                litFloat.DataType is not (PlcDataType.Bool or PlcDataType.String or PlcDataType.Time or PlcDataType.DTL))
            {
                double ld = litFloat.AsDouble;
                if (!double.IsNaN(ld) && !double.IsInfinity(ld) &&
                    (dt == PlcDataType.LReal || Math.Abs(ld) <= float.MaxValue))
                    return Ok();
            }

            return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
        }

        // Các kiểu số nguyên (SInt, USInt, Byte, Int, UInt, Word, DInt, UDInt, DWord, Bcd16, Bcd32)
        var (min, max) = PlcDataTypeHelper.GetNumericBounds(dt);
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long intVal))
        {
            if (intVal >= min && intVal <= max)
                return Ok();
            return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
        }

        if (OperandResolver.TryParseLiteral(raw, out var litInt) &&
            !PlcDataTypeHelper.IsFloatingPoint(litInt.DataType) &&
            litInt.DataType is not (PlcDataType.Bool or PlcDataType.String or PlcDataType.Time or PlcDataType.DTL))
        {
            long lv = litInt.AsInt64;
            if (lv >= min && lv <= max)
                return Ok();
        }

        return Fail("Str.Plc.DbErrInvalidInitialValue", initialValue, dataType);
    }

    public static PlcDbValidationResult ValidateField(
        PlcDataBlock db,
        string fieldName,
        string dataType,
        string initialValue,
        int? manualByteOffset = null,
        int? manualBitOffset = null,
        PlcDbField? editingField = null)
    {
        ArgumentNullException.ThrowIfNull(db);

        string cleanName = (fieldName ?? string.Empty).Trim();
        if (!IsValidIdentifier(cleanName) || (fieldName is not null && (fieldName.Contains('.') || fieldName.Contains('"'))))
            return Fail("Str.Plc.DbErrInvalidFieldName", fieldName ?? string.Empty);

        for (int i = 0; i < db.Fields.Count; i++)
        {
            var other = db.Fields[i];
            if (ReferenceEquals(other, editingField)) continue;
            if (other.Name.Equals(cleanName, StringComparison.OrdinalIgnoreCase))
                return Fail("Str.Plc.DbErrFieldDuplicate", cleanName);
        }

        if (!PlcDataTypeHelper.TryParse(dataType, out var dt))
            return Fail("Str.Plc.DbErrInvalidDataType", dataType ?? string.Empty);

        var initCheck = ValidateInitialValue(dataType, initialValue);
        if (!initCheck.IsValid)
            return initCheck;

        if (manualBitOffset.HasValue)
        {
            if (dt == PlcDataType.Bool)
            {
                if (manualBitOffset.Value < 0 || manualBitOffset.Value > 7)
                    return Fail("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1);
            }
            else if (manualBitOffset.Value != 0)
            {
                return Fail("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1);
            }
        }

        if (manualByteOffset.HasValue)
        {
            int byteOff = manualByteOffset.Value;
            int bitOff = dt == PlcDataType.Bool ? (manualBitOffset ?? 0) : 0;
            int span = dt == PlcDataType.Bool ? 1 : Math.Max(1, PlcDataTypeHelper.ByteSize(dt));

            if (byteOff < 0 || byteOff + span > OperandResolver.MaxDbBytes || bitOff < 0 || bitOff > 7)
                return Fail("Str.Plc.DbErrOffsetOutOfRange", 0, OperandResolver.MaxDbBytes - 1);

            for (int i = 0; i < db.Fields.Count; i++)
            {
                var other = db.Fields[i];
                if (ReferenceEquals(other, editingField)) continue;
                OperandResolver.ComputeNonOptimizedFieldOffset(db, i, out int oByte, out int oBit);
                PlcDataType oDt = PlcDataTypeHelper.ParseOrDefault(other.DataType, PlcDataType.Int);
                if (FieldsOverlap(dt, byteOff, bitOff, oDt, oByte, oBit))
                    return Fail("Str.Plc.DbErrOffsetOverlap", cleanName, other.Name);
            }
        }

        return Ok();
    }

    public static PlcDataBlock AddGlobalDataBlock(
        PlcProgramModel program,
        int dbNumber,
        string name,
        bool isOptimized = true)
    {
        ArgumentNullException.ThrowIfNull(program);
        var check = ValidateDataBlock(program, dbNumber, name);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage, nameof(name));

        string cleanName = PlcAddressHelper.StripQuotes(name).Trim();
        return program.CreateDataBlock(dbNumber, cleanName, PlcDataBlockKind.Global, isOptimized);
    }

    public static int RenameDataBlock(PlcProgramModel program, PlcDataBlock db, string newName)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        if (db.Kind == PlcDataBlockKind.Instance)
            return 0;

        string cleanNew = PlcAddressHelper.StripQuotes(newName ?? string.Empty).Trim();
        if (string.Equals(db.Name, cleanNew, StringComparison.Ordinal))
            return 0;

        var check = ValidateDataBlock(program, db.Number, cleanNew, editingDb: db);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage, nameof(newName));

        string oldName = db.Name;
        db.Name = cleanNew;
        int updated = 1;

        string Rewrite(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            string t = s.Trim();

            // Khớp chính xác tên DB ("OldDb" hoặc OldDb)
            string noQuote = PlcAddressHelper.StripQuotes(t);
            if (noQuote.Equals(oldName, StringComparison.OrdinalIgnoreCase))
            {
                updated++;
                return t.StartsWith('"') ? $"\"{cleanNew}\"" : cleanNew;
            }

            // Khớp truy cập thành viên "OldDb".Field hoặc OldDb.Field (giữ nguyên phần sau dấu chấm đầu tiên)
            int dot = FindFirstMemberDot(t);
            if (dot > 0 && dot < t.Length - 1)
            {
                string left = PlcAddressHelper.StripQuotes(t[..dot].Trim());
                if (left.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                {
                    string right = t[(dot + 1)..];
                    updated++;
                    return $"\"{cleanNew}\".{right}";
                }
            }

            return s;
        }

        PropagateAcrossProgram(program, Rewrite, rewriteTagAddresses: false);
        db.MarkMutated();
        program.MarkLocalMutation();
        return updated;
    }

    public static int RenumberDataBlock(PlcProgramModel program, PlcDataBlock db, int newNumber)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        if (db.Kind == PlcDataBlockKind.Instance)
            return 0;

        if (db.Number == newNumber)
            return 0;

        var check = ValidateDataBlock(program, newNumber, db.Name, editingDb: db);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage, nameof(newNumber));

        int oldNumber = db.Number;
        db.Number = newNumber;
        int updated = 1;

        string Rewrite(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            string t = s.Trim();
            bool quoted = t.StartsWith('"') && t.EndsWith('"') && t.Length >= 2;
            string inner = quoted ? t[1..^1] : t;

            var m = DbPrefixRegex().Match(inner);
            if (!m.Success) return s;

            string rest = m.Groups["rest"].Value;
            if (rest.Length > 0 && rest[0] != '.' && rest[0] != ':')
                return s;

            if (!int.TryParse(m.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) ||
                num != oldNumber)
                return s;

            bool hadPercent = inner.StartsWith('%');
            string rebuilt = $"{(hadPercent ? "%DB" : "DB")}{newNumber}{rest}";
            updated++;
            return quoted ? $"\"{rebuilt}\"" : rebuilt;
        }

        PropagateAcrossProgram(program, Rewrite, rewriteTagAddresses: true);
        db.MarkMutated();
        program.MarkLocalMutation();
        return updated;
    }

    public static bool SetOptimizedMode(PlcProgramModel program, PlcDataBlock db, bool isOptimized)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        if (db.Kind == PlcDataBlockKind.Instance)
            return false;

        if (db.IsOptimized == isOptimized)
            return false;

        // R2: Khi chuyển sang Optimized giữ nguyên ByteOffset/BitOffset đã lưu (không xóa về null)
        db.IsOptimized = isOptimized;
        program.MarkLocalMutation();
        return true;
    }

    public static bool DeleteDataBlock(PlcProgramModel program, PlcDataBlock db)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        if (db.Kind == PlcDataBlockKind.Instance)
            return false;

        if (!program.DataBlocks.Remove(db))
            return false;

        program.MarkLocalMutation();
        return true;
    }

    public static PlcDbField AddField(
        PlcProgramModel program,
        PlcDataBlock db,
        string name,
        string dataType = "Bool",
        string initialValue = "",
        bool retain = false,
        string comment = "")
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        if (db.Kind == PlcDataBlockKind.Instance)
            throw new ArgumentException("Instance DB is read-only and cannot be modified.", nameof(db));

        var check = ValidateField(db, name, dataType, initialValue);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage, nameof(name));

        var field = new PlcDbField
        {
            Name = name.Trim(),
            DataType = NormalizeCanonicalDataTypeName(dataType),
            InitialValue = (initialValue ?? string.Empty).Trim(),
            Retain = retain,
            Comment = comment ?? string.Empty
        };

        db.Fields.Add(field);
        db.MarkMutated();
        program.MarkLocalMutation();
        return field;
    }

    public static int RenameField(PlcProgramModel program, PlcDataBlock db, PlcDbField field, string newName)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(field);

        if (db.Kind == PlcDataBlockKind.Instance)
            return 0;

        string cleanNew = (newName ?? string.Empty).Trim();
        if (string.Equals(field.Name, cleanNew, StringComparison.Ordinal))
            return 0;

        var check = ValidateField(db, cleanNew, field.DataType, field.InitialValue, field.ByteOffset, field.BitOffset, editingField: field);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage, nameof(newName));

        string oldField = field.Name;
        field.Name = cleanNew;
        int updated = 1;

        string Rewrite(string s)
        {
            if (string.IsNullOrWhiteSpace(s)) return s;
            string t = s.Trim();
            int dot = FindFirstMemberDot(t);
            if (dot <= 0 || dot >= t.Length - 1) return s;

            string leftRaw = t[..dot].Trim();
            string leftClean = PlcAddressHelper.StripQuotes(leftRaw);

            bool matchesDb = leftClean.Equals(db.Name, StringComparison.OrdinalIgnoreCase) ||
                             (TryExtractDbNumber(leftClean, out int num) && num == db.Number);
            if (!matchesDb) return s;

            string right = t[(dot + 1)..];
            // Tách tên trường đứng đầu phần right khỏi hậu tố slice/immediate (VD: Speed.%X0, Speed.x0, Speed:P)
            int split = FindFieldSuffixIndex(right);
            string memberPart = split >= 0 ? right[..split] : right;
            string suffixPart = split >= 0 ? right[split..] : string.Empty;

            if (!memberPart.Equals(oldField, StringComparison.OrdinalIgnoreCase))
                return s;

            updated++;
            return $"{leftRaw}.{cleanNew}{suffixPart}";
        }

        PropagateAcrossProgram(program, Rewrite, rewriteTagAddresses: true);
        field.MarkMutated();
        db.MarkMutated();
        program.MarkLocalMutation();
        return updated;
    }

    public static bool UpdateField(
        PlcProgramModel program,
        PlcDataBlock db,
        PlcDbField field,
        string newDataType,
        string newInitialValue,
        bool newRetain,
        int? manualByteOffset,
        int? manualBitOffset,
        string newComment)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(field);

        if (db.Kind == PlcDataBlockKind.Instance)
            return false;

        string normType = NormalizeCanonicalDataTypeName(newDataType);
        string normInit = (newInitialValue ?? string.Empty).Trim();
        string normComment = newComment ?? string.Empty;
        PlcDataType parsedDt = PlcDataTypeHelper.ParseOrDefault(normType, PlcDataType.Int);
        int? normBit = parsedDt == PlcDataType.Bool ? manualBitOffset : (manualBitOffset is null or 0 ? null : manualBitOffset);

        if (string.Equals(field.DataType, normType, StringComparison.Ordinal) &&
            string.Equals(field.InitialValue, normInit, StringComparison.Ordinal) &&
            field.Retain == newRetain &&
            field.ByteOffset == manualByteOffset &&
            field.BitOffset == normBit &&
            string.Equals(field.Comment, normComment, StringComparison.Ordinal))
        {
            return false;
        }

        var check = ValidateField(db, field.Name, normType, normInit, manualByteOffset, normBit, editingField: field);
        if (!check.IsValid)
            throw new ArgumentException(check.ErrorMessage);

        field.DataType = normType;
        field.InitialValue = normInit;
        field.Retain = newRetain;
        field.ByteOffset = manualByteOffset;
        field.BitOffset = parsedDt == PlcDataType.Bool ? normBit : null;
        field.Comment = normComment;
        field.MarkMutated();
        db.MarkMutated();
        program.MarkLocalMutation();
        return true;
    }

    public static bool DeleteField(PlcProgramModel program, PlcDataBlock db, PlcDbField field)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(field);

        if (db.Kind == PlcDataBlockKind.Instance)
            return false;

        if (!db.Fields.Remove(field))
            return false;

        db.MarkMutated();
        program.MarkLocalMutation();
        return true;
    }

    /// <summary>
    /// R2: Tính bảng bố cục địa chỉ cho Non-optimized DB dùng CHUNG MỘT công thức với
    /// <see cref="OperandResolver.ComputeNonOptimizedFieldOffset"/> (không sao chép công thức thứ hai).
    /// </summary>
    public static IReadOnlyList<PlcDbFieldLayoutRow> ComputeNonOptimizedLayout(PlcDataBlock db, out int totalBytes)
    {
        ArgumentNullException.ThrowIfNull(db);
        int count = db.Fields.Count;
        if (count == 0)
        {
            totalBytes = 0;
            return Array.Empty<PlcDbFieldLayoutRow>();
        }

        var byteOffsets = new int[count];
        var bitOffsets = new int[count];
        var dataTypes = new PlcDataType[count];
        var sizeBytes = new int[count];
        var outOfRanges = new bool[count];
        var overlaps = new bool[count];
        int maxEnd = 0;

        for (int i = 0; i < count; i++)
        {
            var fld = db.Fields[i];
            OperandResolver.ComputeNonOptimizedFieldOffset(db, i, out int bOff, out int bitOff);
            PlcDataType dt = PlcDataTypeHelper.ParseOrDefault(fld.DataType, PlcDataType.Int);
            int sz = PlcDataTypeHelper.ByteSize(dt);
            int span = dt == PlcDataType.Bool ? 1 : Math.Max(1, sz);

            byteOffsets[i] = bOff;
            bitOffsets[i] = bitOff;
            dataTypes[i] = dt;
            sizeBytes[i] = sz;
            outOfRanges[i] = bOff < 0 || bOff + span > OperandResolver.MaxDbBytes || bitOff < 0 || bitOff > 7;

            int endByte = bOff + span;
            if (endByte > maxEnd) maxEnd = endByte;
        }

        for (int i = 0; i < count; i++)
        {
            for (int j = i + 1; j < count; j++)
            {
                if (FieldsOverlap(dataTypes[i], byteOffsets[i], bitOffsets[i], dataTypes[j], byteOffsets[j], bitOffsets[j]))
                {
                    overlaps[i] = true;
                    overlaps[j] = true;
                }
            }
        }

        var rows = new List<PlcDbFieldLayoutRow>(count);
        for (int i = 0; i < count; i++)
        {
            var fld = db.Fields[i];
            rows.Add(new PlcDbFieldLayoutRow(
                i,
                fld.Name,
                fld.DataType,
                byteOffsets[i],
                bitOffsets[i],
                sizeBytes[i],
                fld.ByteOffset.HasValue,
                outOfRanges[i],
                overlaps[i]));
        }

        totalBytes = Math.Max(0, maxEnd);
        return rows;
    }

    public static IReadOnlyList<PlcDbUsageReference> FindDataBlockUsages(PlcProgramModel program, PlcDataBlock db)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);

        var results = new List<PlcDbUsageReference>();
        ScanExpressions(program, (locKind, netNum, nodeId, expr) =>
        {
            if (MatchesDataBlockExpression(program, expr, db.Number, db.Name, out bool isAbs))
                results.Add(new PlcDbUsageReference(locKind, netNum, nodeId, expr.Trim(), isAbs));
        });
        return results;
    }

    public static IReadOnlyList<PlcDbUsageReference> FindAbsoluteOffsetUsages(PlcProgramModel program, int dbNumber)
    {
        ArgumentNullException.ThrowIfNull(program);
        var results = new List<PlcDbUsageReference>();
        if (dbNumber <= 0) return results;

        ScanExpressions(program, (locKind, netNum, nodeId, expr) =>
        {
            if (IsAbsoluteDbOffsetExpression(program, expr, dbNumber))
                results.Add(new PlcDbUsageReference(locKind, netNum, nodeId, expr.Trim(), true));
        });
        return results;
    }

    public static IReadOnlyList<PlcDbUsageReference> FindFieldUsages(PlcProgramModel program, PlcDataBlock db, string fieldName)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(db);
        var results = new List<PlcDbUsageReference>();
        string cleanField = (fieldName ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleanField)) return results;

        ScanExpressions(program, (locKind, netNum, nodeId, expr) =>
        {
            if (MatchesFieldExpression(expr, db.Number, db.Name, cleanField))
                results.Add(new PlcDbUsageReference(locKind, netNum, nodeId, expr.Trim(), false));
        });
        return results;
    }

    /// <summary>
    /// R1: Hợp nhất duy nhất 2 nguồn Instance DB chỉ đọc (<see cref="PlcProgramModel.DataBlocks"/> loại
    /// <see cref="PlcDataBlockKind.Instance"/> và nguồn legacy từ <see cref="PlcProgramModel.GetAllDataBlocks"/>),
    /// khử trùng theo số %DBn và sắp xếp ổn định theo %DBn tăng dần.
    /// </summary>
    public static IReadOnlyList<PlcReadOnlyInstanceDbInfo> GetReadOnlyInstanceDataBlocks(PlcProgramModel program)
    {
        ArgumentNullException.ThrowIfNull(program);

        var globalNums = new HashSet<int>();
        var byNumber = new Dictionary<int, PlcReadOnlyInstanceDbInfo>();

        // Ưu tiên 1: Các bản ghi khai báo tường minh trong program.DataBlocks
        for (int i = 0; i < program.DataBlocks.Count; i++)
        {
            var db = program.DataBlocks[i];
            if (db.Number <= 0) continue;

            if (db.Kind == PlcDataBlockKind.Global)
            {
                globalNums.Add(db.Number);
                continue;
            }

            if (byNumber.ContainsKey(db.Number)) continue;

            string dbType = ResolveInstanceDbType(program, db.Number, db.OwnerBlockRef);
            IReadOnlyList<PlcDbMemberDescriptor> members = db.Fields.Count > 0
                ? db.Fields.Select(f => new PlcDbMemberDescriptor(f.Name, f.DataType, f.Comment)).ToList()
                : PlcAddressHelper.GetDbMembers(dbType);

            byNumber[db.Number] = new PlcReadOnlyInstanceDbInfo(
                db.Number,
                db.Name,
                dbType,
                db.OwnerBlockRef,
                members);
        }

        // Ưu tiên 2: Nguồn legacy từ GetAllDataBlocks() (Tags / Networks), bỏ qua Global DB và số đã có
        var allDbs = program.GetAllDataBlocks();
        for (int i = 0; i < allDbs.Count; i++)
        {
            var entry = allDbs[i];
            if (!TryExtractDbNumber(PlcProgramModel.NormalizeAddress(entry.Address), out int dbNum))
                continue;
            if (globalNums.Contains(dbNum) || byNumber.ContainsKey(dbNum))
                continue;
            if (entry.DataType.Equals("DB", StringComparison.OrdinalIgnoreCase))
                continue;

            string dbType = string.IsNullOrWhiteSpace(entry.DataType) ? "IEC_Timer" : entry.DataType;
            byNumber[dbNum] = new PlcReadOnlyInstanceDbInfo(
                dbNum,
                string.IsNullOrWhiteSpace(entry.Name) ? $"DB{dbNum}" : PlcAddressHelper.StripQuotes(entry.Name),
                dbType,
                null,
                PlcAddressHelper.GetDbMembers(dbType));
        }

        return byNumber.Values.OrderBy(x => x.DbNumber).ToList();
    }

    /// <summary>
    /// R4: Sinh danh sách gợi ý <c>"DbName".FieldName</c> dùng chung cho cả Autocomplete WPF lẫn
    /// Quick Tag Picker Chips Avalonia, hỗ trợ ưu tiên theo kiểu chân <paramref name="pinType"/> và thứ tự ổn định.
    /// </summary>
    public static IReadOnlyList<PlcDbMemberSuggestion> EnumerateDbMemberSuggestions(
        PlcProgramModel program,
        string? pinType = null)
    {
        ArgumentNullException.ThrowIfNull(program);

        var items = new List<(int Rank, int DbNumber, int FieldIndex, PlcDbMemberSuggestion Suggestion)>();
        bool hasPinFilter = !string.IsNullOrWhiteSpace(pinType);
        string normalizedPin = hasPinFilter ? pinType!.Trim() : string.Empty;

        var orderedDbs = program.DataBlocks
            .Where(d => d.Kind == PlcDataBlockKind.Global && d.Number > 0)
            .OrderBy(d => d.Number);

        foreach (var db in orderedDbs)
        {
            for (int f = 0; f < db.Fields.Count; f++)
            {
                var fld = db.Fields[f];
                if (string.IsNullOrWhiteSpace(fld.Name)) continue;

                int rank = hasPinFilter ? ComputePinTypeMatchRank(fld.DataType, normalizedPin) : 0;
                var suggestion = new PlcDbMemberSuggestion(
                    db.Number,
                    db.Name,
                    fld.Name,
                    fld.DataType,
                    $"\"{db.Name}\".{fld.Name}");
                items.Add((rank, db.Number, f, suggestion));
            }
        }

        if (hasPinFilter)
        {
            items.Sort((a, b) =>
            {
                int r = a.Rank.CompareTo(b.Rank);
                if (r != 0) return r;
                int d = a.DbNumber.CompareTo(b.DbNumber);
                if (d != 0) return d;
                return a.FieldIndex.CompareTo(b.FieldIndex);
            });
        }

        var result = new List<PlcDbMemberSuggestion>(items.Count);
        for (int i = 0; i < items.Count; i++)
            result.Add(items[i].Suggestion);
        return result;
    }

    // ─── Internal Helpers ──────────────────────────────────────────────────────

    private static string NormalizeCanonicalDataTypeName(string? dataType)
    {
        if (PlcDataTypeHelper.TryParse(dataType, out var dt))
            return dt.ToString();
        return string.IsNullOrWhiteSpace(dataType) ? "Bool" : dataType.Trim();
    }

    private static int ComputePinTypeMatchRank(string fieldType, string pinType)
    {
        if (fieldType.Equals(pinType, StringComparison.OrdinalIgnoreCase))
            return 0;

        bool pinIsBool = pinType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
        bool fldIsBool = fieldType.Equals("Bool", StringComparison.OrdinalIgnoreCase);
        if (pinIsBool)
            return fldIsBool ? 0 : 2;

        bool pinIsTime = pinType.Equals("Time", StringComparison.OrdinalIgnoreCase);
        if (pinIsTime)
        {
            if (fieldType.Equals("DInt", StringComparison.OrdinalIgnoreCase) ||
                fieldType.Equals("Int", StringComparison.OrdinalIgnoreCase))
                return 1;
            return 2;
        }

        bool pinIsString = pinType.Equals("String", StringComparison.OrdinalIgnoreCase);
        if (pinIsString)
            return fieldType.Equals("Char", StringComparison.OrdinalIgnoreCase) ? 1 : 2;

        bool pinIsDtl = pinType.Equals("DTL", StringComparison.OrdinalIgnoreCase);
        if (pinIsDtl)
            return 2;

        // Các kiểu số học (Byte/Word/DWord/SInt/USInt/Int/UInt/DInt/UDInt/Real/LReal)
        if (IsNumericDataTypeName(pinType) && IsNumericDataTypeName(fieldType))
            return 1;

        return 2;
    }

    private static bool IsNumericDataTypeName(string typeName) =>
        PlcDataTypeHelper.TryParse(typeName, out var dt) &&
        dt is not (PlcDataType.Bool or PlcDataType.String or PlcDataType.DTL);

    private static string ResolveInstanceDbType(PlcProgramModel program, int dbNumber, string? ownerBlockRef)
    {
        string norm = $"%DB{dbNumber}";
        for (int i = 0; i < program.Tags.Count; i++)
        {
            if (PlcProgramModel.NormalizeAddress(program.Tags[i].Address).Equals(norm, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(program.Tags[i].DataType))
                return program.Tags[i].DataType;
        }

        foreach (var net in program.EnumerateAllNetworks())
        {
            if (net.Graph is not null)
            {
                for (int i = 0; i < net.Graph.Nodes.Count; i++)
                {
                    var gn = net.Graph.Nodes[i];
                    if (gn.RequiresInstanceDb &&
                        PlcProgramModel.NormalizeAddress(gn.Operand).Equals(norm, StringComparison.OrdinalIgnoreCase))
                        return PlcPinSchema.GetInstanceDbDataType(gn.Kind);
                }
            }
        }

        return !string.IsNullOrWhiteSpace(ownerBlockRef) ? ownerBlockRef : "IEC_Timer";
    }

    private static bool FieldsOverlap(
        PlcDataType dtA, int byteA, int bitA,
        PlcDataType dtB, int byteB, int bitB)
    {
        if (dtA == PlcDataType.Bool && dtB == PlcDataType.Bool)
            return byteA == byteB && bitA == bitB;

        int spanA = dtA == PlcDataType.Bool ? 1 : Math.Max(1, PlcDataTypeHelper.ByteSize(dtA));
        int spanB = dtB == PlcDataType.Bool ? 1 : Math.Max(1, PlcDataTypeHelper.ByteSize(dtB));

        int startA = byteA;
        int endA = byteA + spanA;
        int startB = byteB;
        int endB = byteB + spanB;
        return startA < endB && startB < endA;
    }

    private static int FindFirstMemberDot(string text)
    {
        bool inQuotes = false;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '"') { inQuotes = !inQuotes; continue; }
            if (c == '.' && !inQuotes) return i;
        }
        return -1;
    }

    private static int FindFieldSuffixIndex(string right)
    {
        for (int i = 0; i < right.Length; i++)
        {
            if (right[i] == '.' || right[i] == ':')
                return i;
        }
        return -1;
    }

    private static bool MatchesDataBlockExpression(
        PlcProgramModel program,
        string expr,
        int dbNumber,
        string dbName,
        out bool isAbsoluteOffset)
    {
        isAbsoluteOffset = false;
        if (string.IsNullOrWhiteSpace(expr)) return false;
        string t = expr.Trim();

        // 1. Kiểm tra truy cập offset tuyệt đối trực tiếp hoặc qua Tag/Slice
        if (IsAbsoluteDbOffsetExpression(program, t, dbNumber))
        {
            isAbsoluteOffset = true;
            return true;
        }

        // 2. Truy cập trực tiếp dạng %DBn / %DBn.Field / DBn.Field
        string unquotedWhole = PlcAddressHelper.StripQuotes(t);
        if (TryExtractDbNumber(unquotedWhole, out int directNum) && directNum == dbNumber)
            return true;

        // 3. Truy cập biểu tượng "DbName".Field / DbName.Field / "DbName"
        if (unquotedWhole.Equals(dbName, StringComparison.OrdinalIgnoreCase))
            return true;

        int dot = FindFirstMemberDot(t);
        if (dot > 0 && dot < t.Length - 1)
        {
            string leftClean = PlcAddressHelper.StripQuotes(t[..dot].Trim());
            if (leftClean.Equals(dbName, StringComparison.OrdinalIgnoreCase))
                return true;
            if (TryExtractDbNumber(leftClean, out int leftNum) && leftNum == dbNumber)
                return true;
        }

        return false;
    }

    private static bool IsAbsoluteDbOffsetExpression(PlcProgramModel program, string expr, int dbNumber)
    {
        if (string.IsNullOrWhiteSpace(expr)) return false;
        string t = expr.Trim();
        string inner = PlcAddressHelper.StripQuotes(t);

        if (IsRawAbsoluteDbOffset(inner, dbNumber))
            return true;

        // Kiểm tra trường hợp Tag hoặc Tag Slice ("DbTag" / "DbTag".%X0 / "DbTag".x0) trỏ vào %DBn.DB...
        int dot = FindFirstMemberDot(t);
        string tagCandidate = dot > 0 ? PlcAddressHelper.StripQuotes(t[..dot].Trim()) : inner;
        if (tagCandidate.EndsWith(":P", StringComparison.OrdinalIgnoreCase))
            tagCandidate = tagCandidate[..^2];

        var tag = program.FindTagByNameFast(tagCandidate);
        if (tag is not null && !string.IsNullOrWhiteSpace(tag.Address))
        {
            string normTagAddr = PlcProgramModel.NormalizeAddress(tag.Address);
            if (IsRawAbsoluteDbOffset(normTagAddr, dbNumber))
                return true;
        }

        return false;
    }

    private static bool IsRawAbsoluteDbOffset(string candidate, int dbNumber)
    {
        var m = DbPrefixRegex().Match(candidate.Trim());
        if (!m.Success) return false;
        if (!int.TryParse(m.Groups["num"].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int num) ||
            num != dbNumber)
            return false;
        string rest = m.Groups["rest"].Value;
        return DbAbsoluteOffsetSuffixRegex().IsMatch(rest);
    }

    private static bool MatchesFieldExpression(string expr, int dbNumber, string dbName, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(expr)) return false;
        string t = expr.Trim();
        int dot = FindFirstMemberDot(t);
        if (dot <= 0 || dot >= t.Length - 1) return false;

        string leftClean = PlcAddressHelper.StripQuotes(t[..dot].Trim());
        bool matchesDb = leftClean.Equals(dbName, StringComparison.OrdinalIgnoreCase) ||
                         (TryExtractDbNumber(leftClean, out int num) && num == dbNumber);
        if (!matchesDb) return false;

        string right = t[(dot + 1)..];
        int split = FindFieldSuffixIndex(right);
        string memberPart = split >= 0 ? right[..split] : right;
        return memberPart.Equals(fieldName, StringComparison.OrdinalIgnoreCase);
    }

    private static void PropagateAcrossProgram(
        PlcProgramModel program,
        Func<string, string> rewrite,
        bool rewriteTagAddresses)
    {
        void WalkBranch(LadderBranch branch)
        {
            foreach (var n in branch.Nodes)
            {
                if (n.Kind == LadderElementKind.ParallelBlock && n.Branches is not null)
                {
                    foreach (var sub in n.Branches) WalkBranch(sub);
                    continue;
                }

                n.SymbolName = rewrite(n.SymbolName);
                n.Address = rewrite(n.Address);
                n.Param1 = rewrite(n.Param1);
                n.Param2 = rewrite(n.Param2);
                n.ExtraParam = rewrite(n.ExtraParam);
                n.OutputAddress = rewrite(n.OutputAddress);
                if (n.ExtraInputs is not null)
                {
                    for (int i = 0; i < n.ExtraInputs.Count; i++)
                        n.ExtraInputs[i] = rewrite(n.ExtraInputs[i]);
                }
                if (n.ExtraOutputs is not null)
                {
                    for (int i = 0; i < n.ExtraOutputs.Count; i++)
                        n.ExtraOutputs[i] = rewrite(n.ExtraOutputs[i]);
                }
            }
        }

        void WalkGraph(LadderNetworkGraph? graph)
        {
            if (graph is null) return;
            bool graphModified = false;

            foreach (var gn in graph.Nodes)
            {
                string nextSym = rewrite(gn.SymbolName);
                if (!string.Equals(nextSym, gn.SymbolName, StringComparison.Ordinal))
                {
                    gn.SymbolName = nextSym;
                    graphModified = true;
                }

                string nextOp = rewrite(gn.Operand);
                if (!string.Equals(nextOp, gn.Operand, StringComparison.Ordinal))
                {
                    gn.Operand = nextOp;
                    graphModified = true;
                }

                foreach (var kv in gn.Pins)
                {
                    string nextPinSym = rewrite(kv.Value.SymbolName);
                    if (!string.Equals(nextPinSym, kv.Value.SymbolName, StringComparison.Ordinal))
                    {
                        kv.Value.SymbolName = nextPinSym;
                        graphModified = true;
                    }

                    string nextExpr = rewrite(kv.Value.Expression);
                    if (!string.Equals(nextExpr, kv.Value.Expression, StringComparison.Ordinal))
                    {
                        kv.Value.Expression = nextExpr;
                        graphModified = true;
                    }
                }
            }

            // Ràng buộc S1: mọi graph bị sửa bắt buộc tăng StructureVersion để vô hiệu layout cache
            if (graphModified)
                graph.IncrementStructureVersion();
        }

        foreach (var net in program.EnumerateAllNetworks())
        {
            if (net.MainBranch is not null) WalkBranch(net.MainBranch);
            WalkGraph(net.Graph);
        }

        for (int i = 0; i < program.WatchEntries.Count; i++)
            program.WatchEntries[i].Expression = rewrite(program.WatchEntries[i].Expression);

        for (int i = 0; i < program.ForceEntries.Count; i++)
            program.ForceEntries[i].Address = rewrite(program.ForceEntries[i].Address);

        if (rewriteTagAddresses)
        {
            for (int i = 0; i < program.Tags.Count; i++)
                program.Tags[i].Address = rewrite(program.Tags[i].Address);
        }
    }

    private static void ScanExpressions(
        PlcProgramModel program,
        Action<string, int, string?, string> visitor)
    {
        void WalkBranch(int netNum, LadderBranch branch)
        {
            foreach (var n in branch.Nodes)
            {
                if (n.Kind == LadderElementKind.ParallelBlock && n.Branches is not null)
                {
                    foreach (var sub in n.Branches) WalkBranch(netNum, sub);
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(n.Address)) visitor("Network", netNum, n.Id, n.Address);
                if (!string.IsNullOrWhiteSpace(n.Param1)) visitor("Network", netNum, n.Id, n.Param1);
                if (!string.IsNullOrWhiteSpace(n.Param2)) visitor("Network", netNum, n.Id, n.Param2);
                if (!string.IsNullOrWhiteSpace(n.ExtraParam)) visitor("Network", netNum, n.Id, n.ExtraParam);
                if (!string.IsNullOrWhiteSpace(n.OutputAddress)) visitor("Network", netNum, n.Id, n.OutputAddress);
                if (n.ExtraInputs is not null)
                {
                    for (int i = 0; i < n.ExtraInputs.Count; i++)
                        if (!string.IsNullOrWhiteSpace(n.ExtraInputs[i]))
                            visitor("Network", netNum, n.Id, n.ExtraInputs[i]);
                }
                if (n.ExtraOutputs is not null)
                {
                    for (int i = 0; i < n.ExtraOutputs.Count; i++)
                        if (!string.IsNullOrWhiteSpace(n.ExtraOutputs[i]))
                            visitor("Network", netNum, n.Id, n.ExtraOutputs[i]);
                }
            }
        }

        void WalkGraph(int netNum, LadderNetworkGraph? graph)
        {
            if (graph is null) return;
            foreach (var gn in graph.Nodes)
            {
                if (!string.IsNullOrWhiteSpace(gn.Operand))
                    visitor("Network", netNum, gn.Id, gn.Operand);
                foreach (var kv in gn.Pins)
                {
                    if (!string.IsNullOrWhiteSpace(kv.Value.Expression))
                        visitor("Network", netNum, gn.Id, kv.Value.Expression);
                }
            }
        }

        int netNum = 0;
        foreach (var net in program.EnumerateAllNetworks())
        {
            netNum++;
            // Nếu Network đã có Graph (Schema v2.0), quét Graph để không nhân đôi tham chiếu với MainBranch
            if (net.Graph is not null && net.Graph.Nodes.Count > 0)
                WalkGraph(netNum, net.Graph);
            else if (net.MainBranch is not null)
                WalkBranch(netNum, net.MainBranch);
        }

        for (int i = 0; i < program.WatchEntries.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(program.WatchEntries[i].Expression))
                visitor("Watch", 0, null, program.WatchEntries[i].Expression);
        }

        for (int i = 0; i < program.ForceEntries.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(program.ForceEntries[i].Address))
                visitor("Force", 0, null, program.ForceEntries[i].Address);
        }

        for (int i = 0; i < program.Tags.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(program.Tags[i].Address))
                visitor("Tag", 0, null, program.Tags[i].Address);
        }
    }
}
