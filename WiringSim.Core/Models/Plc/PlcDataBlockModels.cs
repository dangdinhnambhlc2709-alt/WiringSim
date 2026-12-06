namespace WiringSim.Models.Plc;

/// <summary>
/// Phân loại Data Block chuẩn Siemens S7-1200 (Global DB hoặc Instance DB).
/// </summary>
public enum PlcDataBlockKind
{
    Global = 0,
    Instance = 1
}

/// <summary>
/// Định nghĩa một trường (Field) trong Data Block của PLC S7-1200.
/// </summary>
public sealed class PlcDbField
{
    private string _name = string.Empty;
    private string _dataType = "Bool";
    private string _initialValue = string.Empty;
    private bool _retain;
    private int? _byteOffset;
    private int? _bitOffset;

    internal int MutationVersion { get; private set; }
    internal void MarkMutated() => MutationVersion++;

    public string Name
    {
        get => _name;
        set { if (!string.Equals(_name, value, StringComparison.Ordinal)) { _name = value; MutationVersion++; } }
    }

    public string DataType
    {
        get => _dataType;
        set { if (!string.Equals(_dataType, value, StringComparison.Ordinal)) { _dataType = value; MutationVersion++; } }
    }

    public string InitialValue
    {
        get => _initialValue;
        set { if (!string.Equals(_initialValue, value, StringComparison.Ordinal)) { _initialValue = value; MutationVersion++; } }
    }

    public bool Retain
    {
        get => _retain;
        set { if (_retain != value) { _retain = value; MutationVersion++; } }
    }

    public int? ByteOffset
    {
        get => _byteOffset;
        set { if (_byteOffset != value) { _byteOffset = value; MutationVersion++; } }
    }

    public int? BitOffset
    {
        get => _bitOffset;
        set { if (_bitOffset != value) { _bitOffset = value; MutationVersion++; } }
    }

    public string Comment { get; set; } = string.Empty;

    public PlcDbField Clone() => new()
    {
        Name = Name,
        DataType = DataType,
        InitialValue = InitialValue,
        Retain = Retain,
        ByteOffset = ByteOffset,
        BitOffset = BitOffset,
        Comment = Comment
    };
}

/// <summary>
/// Khai báo Data Block chuẩn Siemens S7-1200 (FEAT-001):
/// - DB tạo mới mặc định <see cref="IsOptimized"/> = <c>true</c> (chỉ truy cập biểu tượng, cấm offset tuyệt đối).
/// - DB legacy không khai báo trong <see cref="PlcProgramModel.DataBlocks"/> giữ chế độ Non-optimized tương thích ngược.
/// </summary>
public sealed class PlcDataBlock
{
    private int _number = 1;
    private string _name = "DB1";
    private PlcDataBlockKind _kind = PlcDataBlockKind.Global;
    private bool _isOptimized = true;

    internal int MutationVersion { get; private set; }
    internal void MarkMutated() => MutationVersion++;

    public int Number
    {
        get => _number;
        set { if (_number != value) { _number = value; MutationVersion++; } }
    }

    public string Name
    {
        get => _name;
        set { if (!string.Equals(_name, value, StringComparison.Ordinal)) { _name = value; MutationVersion++; } }
    }

    public PlcDataBlockKind Kind
    {
        get => _kind;
        set { if (_kind != value) { _kind = value; MutationVersion++; } }
    }

    public bool IsOptimized
    {
        get => _isOptimized;
        set { if (_isOptimized != value) { _isOptimized = value; MutationVersion++; } }
    }

    public string? OwnerBlockRef { get; set; }
    public List<PlcDbField> Fields { get; set; } = new();

    /// <summary>
    /// Tra cứu nhanh trường theo tên không cấp phát bộ nhớ rác (Zero-GC).
    /// </summary>
    public PlcDbField? FindFieldFast(string fieldName, out int fieldIndex)
    {
        fieldIndex = -1;
        if (string.IsNullOrWhiteSpace(fieldName))
            return null;

        for (int i = 0; i < Fields.Count; i++)
        {
            if (Fields[i].Name.Equals(fieldName, StringComparison.OrdinalIgnoreCase))
            {
                fieldIndex = i;
                return Fields[i];
            }
        }

        return null;
    }

    public PlcDataBlock Clone()
    {
        var copy = new PlcDataBlock
        {
            Number = Number,
            Name = Name,
            Kind = Kind,
            IsOptimized = IsOptimized,
            OwnerBlockRef = OwnerBlockRef,
            Fields = new List<PlcDbField>(Fields.Count)
        };
        for (int i = 0; i < Fields.Count; i++)
            copy.Fields.Add(Fields[i].Clone());
        return copy;
    }
}
