using System.Collections.Concurrent;
using WiringSim.Models.Enums;

namespace WiringSim.Models.Plc;

/// <summary>
/// Tên chân chuẩn Siemens TIA Portal dùng thống nhất cho AST/Graph, Compiler, Runtime và Serialization.
/// </summary>
public static class PlcPinNames
{
    // Chân điều khiển Boolean (BooleanFlow)
    public const string In = "IN";
    public const string Out = "OUT";
    public const string En = "EN";
    public const string Eno = "ENO";
    public const string Q = "Q";
    public const string Qu = "QU";
    public const string Qd = "QD";
    public const string R = "R";
    public const string S = "S";
    public const string S1 = "S1";
    public const string R1 = "R1";
    public const string Cu = "CU";
    public const string Cd = "CD";
    public const string Ld = "LD";
    public const string Clk = "CLK";

    // Chân tham số / giá trị (ValueParameter)
    public const string Pt = "PT";
    public const string Et = "ET";
    public const string Pv = "PV";
    public const string Cv = "CV";
    public const string In1 = "IN1";
    public const string In2 = "IN2";
    public const string In0 = "IN0";
    public const string Val = "VAL";
    public const string Value = "VALUE";
    public const string Min = "MIN";
    public const string Max = "MAX";
    public const string Mn = "MN";
    public const string Mx = "MX";
    public const string Out1 = "OUT1";
    public const string Out0 = "OUT0";
    public const string Out2 = "OUT2";
    public const string InOut = "IN_OUT";
    public const string N = "N";
    public const string MBit = "M_BIT";
    public const string Count = "COUNT";
    public const string Src = "SRC";
    public const string Src1 = "SRC1";
    public const string Src2 = "SRC2";
    public const string Dest = "DEST";
    public const string Dst = "DST";
    public const string Arr = "ARR";
    public const string Dim = "DIM";
    public const string Base = "BASE";
    public const string Index = "INDEX";
    public const string Db = "DB";
    public const string Type = "TYPE";
    public const string K = "K";
    public const string Match = "MATCH";
    public const string G = "G";
    public const string Else = "ELSE";
    public const string PwEn = "PW_EN";
    public const string Ret = "RET";
    public const string Error = "ERROR";
    public const string Id = "ID";
    public const string Mem = "MEM";
    public const string L = "L";
    public const string P = "P";
    public const string LP = "L_P";
    public const string Pwm = "PWM";
    public const string Enable = "ENABLE";
    public const string Freq = "FREQ";
    public const string Hsc = "HSC";
    public const string NewCv = "NEW_CV";
    public const string DirRv = "DIR_RV";
    public const string Setpoint = "SETPOINT";
    public const string Input = "INPUT";
    public const string Gains = "GAINS";
    public const string Output = "OUTPUT";
    public const string Status = "STATUS";
    public const string Port = "PORT";
    public const string Baud = "BAUD";
    public const string Parity = "PARITY";
    public const string MbAddr = "MB_ADDR";
    public const string Mode = "MODE";
    public const string UnitId = "UNIT_ID";
    public const string MbMode = "MB_MODE";
    public const string AddrLen = "ADDR_LEN";
    public const string DataPtr = "DATA_PTR";
}

public enum PlcPinDirection
{
    Input = 0,
    Output = 1,
    InOut = 2
}

public enum PlcPinCategory
{
    /// <summary>Chân điều khiển logic Boolean (cho phép nối tiếp điểm và nhánh mạch song song vào/ra).</summary>
    BooleanFlow = 0,

    /// <summary>Chân tham số / giá trị (nhập hằng số trực tiếp HOẶC gán địa chỉ Tag %MW, %MD, %DB...).</summary>
    ValueParameter = 1,

    /// <summary>Địa chỉ trên đỉnh phần tử (DB instance của Timer/Counter, Bit Q của RS/SR, toán hạng Contact/Coil).</summary>
    InstanceHeader = 2
}

/// <summary>
/// Siêu dữ liệu chuẩn hóa mô tả một chân (Pin) của phần tử / khối hàm PLC theo chuẩn TIA Portal.
/// </summary>
public sealed record PlcPinDefinition(
    string Name,
    PlcPinDirection Direction,
    PlcPinCategory Category,
    string DefaultDataType = "Bool",
    bool IsRequired = false,
    bool AllowBranchWiring = false,
    bool AllowDirectOperand = true,
    bool AllowLiteralConstant = false,
    bool MustBeWritable = false);

/// <summary>
/// Sơ đồ phân loại chân (Pin Schema) thống nhất cho toàn bộ các phần tử và khối hàm PLC chuẩn Siemens TIA Portal.
/// </summary>
public static class PlcPinSchema
{
    private static readonly PlcPinDefinition FlowInReq =
        new(PlcPinNames.In, PlcPinDirection.Input, PlcPinCategory.BooleanFlow, "Bool", IsRequired: true, AllowBranchWiring: true, AllowDirectOperand: false);

    private static readonly PlcPinDefinition FlowOut =
        new(PlcPinNames.Out, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, "Bool", IsRequired: false, AllowBranchWiring: true, AllowDirectOperand: false);

    private static readonly PlcPinDefinition FlowEnReq =
        new(PlcPinNames.En, PlcPinDirection.Input, PlcPinCategory.BooleanFlow, "Bool", IsRequired: true, AllowBranchWiring: true, AllowDirectOperand: false);

    private static readonly PlcPinDefinition FlowEno =
        new(PlcPinNames.Eno, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, "Bool", IsRequired: false, AllowBranchWiring: true, AllowDirectOperand: false);

    private static readonly PlcPinDefinition FlowQ =
        new(PlcPinNames.Q, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, "Bool", IsRequired: false, AllowBranchWiring: true, AllowDirectOperand: false);

    private static PlcPinDefinition BoolFlowIn(string name, bool required = false, bool allowDirectOperand = true) =>
        new(name, PlcPinDirection.Input, PlcPinCategory.BooleanFlow, "Bool", IsRequired: required, AllowBranchWiring: true, AllowDirectOperand: allowDirectOperand, AllowLiteralConstant: allowDirectOperand);

    private static PlcPinDefinition BoolFlowOut(string name) =>
        new(name, PlcPinDirection.Output, PlcPinCategory.BooleanFlow, "Bool", IsRequired: false, AllowBranchWiring: true, AllowDirectOperand: false);

    private static PlcPinDefinition ValIn(string name, string dataType, bool required = true) =>
        new(name, PlcPinDirection.Input, PlcPinCategory.ValueParameter, dataType, IsRequired: required, AllowBranchWiring: false, AllowDirectOperand: true, AllowLiteralConstant: true, MustBeWritable: false);

    private static PlcPinDefinition ValOut(string name, string dataType, bool required = true) =>
        new(name, PlcPinDirection.Output, PlcPinCategory.ValueParameter, dataType, IsRequired: required, AllowBranchWiring: false, AllowDirectOperand: true, AllowLiteralConstant: false, MustBeWritable: true);

    private static PlcPinDefinition ValInOut(string name, string dataType, bool required = true) =>
        new(name, PlcPinDirection.InOut, PlcPinCategory.ValueParameter, dataType, IsRequired: required, AllowBranchWiring: false, AllowDirectOperand: true, AllowLiteralConstant: false, MustBeWritable: true);

    private static readonly ConcurrentDictionary<LadderElementKind, IReadOnlyList<PlcPinDefinition>> _cache = new();

    /// <summary>
    /// Lấy danh sách định nghĩa chân (Pin) chuẩn TIA Portal cho một loại phần tử Ladder (an toàn đa luồng).
    /// </summary>
    public static IReadOnlyList<PlcPinDefinition> GetPins(LadderElementKind kind) =>
        _cache.GetOrAdd(kind, BuildPinsForKind);

    public static PlcPinDefinition? GetPin(LadderElementKind kind, string pinName)
    {
        if (string.IsNullOrWhiteSpace(pinName)) return null;
        foreach (var p in GetPins(kind))
        {
            if (p.Name.Equals(pinName, StringComparison.OrdinalIgnoreCase))
                return p;
        }

        // Hỗ trợ chân động IN3..IN16 và OUT2..OUT16 cho các khối đa đầu vào / đầu ra
        if (PlcInstructionCatalog.SupportsMultiInput(kind) &&
            pinName.StartsWith("IN", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(pinName[2..], out int inIdx) && inIdx >= 2)
        {
            return ValIn(pinName.ToUpperInvariant(), "Int", required: false);
        }

        if (PlcInstructionCatalog.SupportsMultiOutput(kind) &&
            pinName.StartsWith("OUT", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(pinName[3..], out int outIdx) && outIdx >= 2)
        {
            return ValOut(pinName.ToUpperInvariant(), "Int", required: false);
        }

        return null;
    }

    /// <summary>
    /// Trả về tên chân BooleanFlow đầu vào chính (nhận dòng RLO từ bên trái trong chuỗi nối tiếp).
    /// </summary>
    public static string GetPrimaryFlowInputPin(LadderElementKind kind) => kind switch
    {
        LadderElementKind.FlipFlopRS => PlcPinNames.R,
        LadderElementKind.FlipFlopSR => PlcPinNames.S,
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTUD => PlcPinNames.Cu,
        LadderElementKind.CounterCTD => PlcPinNames.Cd,
        LadderElementKind.RTrig or LadderElementKind.FTrig => PlcPinNames.Clk,
        LadderElementKind.ContactNO or LadderElementKind.ContactNC or LadderElementKind.InvertRLO or
        LadderElementKind.CoilOut or LadderElementKind.CoilNegate or LadderElementKind.CoilSet or LadderElementKind.CoilReset or
        LadderElementKind.SetBitField or LadderElementKind.ResetBitField or
        LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative or
        LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative or
        LadderElementKind.PTrig or LadderElementKind.NTrig or
        LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTP or LadderElementKind.TimerTONR or
        LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTP or LadderElementKind.CoilTONR or
        LadderElementKind.CoilRT or LadderElementKind.CoilPT or
        LadderElementKind.BranchJunction or
        LadderElementKind.OpenBranchStub or
        LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.Return => PlcPinNames.In,
        _ => PlcPinNames.En
    };

    /// <summary>
    /// Trả về tên chân BooleanFlow đầu ra chính (truyền dòng RLO sang bên phải trong chuỗi nối tiếp).
    /// </summary>
    public static string GetPrimaryFlowOutputPin(LadderElementKind kind) => kind switch
    {
        LadderElementKind.FlipFlopRS or LadderElementKind.FlipFlopSR or
        LadderElementKind.RTrig or LadderElementKind.FTrig or
        LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTP or LadderElementKind.TimerTONR or
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD => PlcPinNames.Q,
        LadderElementKind.CounterCTUD => PlcPinNames.Qu,
        LadderElementKind.ContactNO or LadderElementKind.ContactNC or LadderElementKind.InvertRLO or
        LadderElementKind.CoilOut or LadderElementKind.CoilNegate or LadderElementKind.CoilSet or LadderElementKind.CoilReset or
        LadderElementKind.SetBitField or LadderElementKind.ResetBitField or
        LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative or
        LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative or
        LadderElementKind.PTrig or LadderElementKind.NTrig or
        LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTP or LadderElementKind.CoilTONR or
        LadderElementKind.CoilRT or LadderElementKind.CoilPT or
        LadderElementKind.BranchJunction or
        LadderElementKind.OpenBranchStub or
        LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.Return => PlcPinNames.Out,
        _ => PlcPinNames.Eno
    };

    public static bool IsBooleanFlowInputPin(LadderElementKind kind, string pinName)
    {
        var def = GetPin(kind, pinName);
        return def is { Category: PlcPinCategory.BooleanFlow, Direction: PlcPinDirection.Input };
    }

    public static bool IsBooleanFlowOutputPin(LadderElementKind kind, string pinName)
    {
        var def = GetPin(kind, pinName);
        return def is { Category: PlcPinCategory.BooleanFlow, Direction: PlcPinDirection.Output };
    }

    public static IReadOnlyList<PlcPinDefinition> GetBooleanFlowInputPins(LadderElementKind kind) =>
        GetPins(kind).Where(p => p.Category == PlcPinCategory.BooleanFlow && p.Direction == PlcPinDirection.Input).ToList();

    public static IReadOnlyList<PlcPinDefinition> GetBooleanFlowOutputPins(LadderElementKind kind) =>
        GetPins(kind).Where(p => p.Category == PlcPinCategory.BooleanFlow && p.Direction == PlcPinDirection.Output).ToList();

    public static IReadOnlyList<PlcPinDefinition> GetValueParameterPins(LadderElementKind kind) =>
        GetPins(kind).Where(p => p.Category == PlcPinCategory.ValueParameter).ToList();

    /// <summary>
    /// Cho biết phần tử này yêu cầu cấp phát bản thể Data Block (%DBn) riêng (Timer, Counter, R_TRIG/F_TRIG, PID, PWM, HSC, Modbus).
    /// </summary>
    public static bool RequiresInstanceDb(LadderElementKind kind) => kind is
        LadderElementKind.TimerTP or LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTONR or
        LadderElementKind.CoilTP or LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTONR or
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD or
        LadderElementKind.RTrig or LadderElementKind.FTrig or
        LadderElementKind.CtrlPwm or LadderElementKind.CtrlHsc or LadderElementKind.PidCompact or
        LadderElementKind.ModbusCommLoad or LadderElementKind.ModbusMaster or LadderElementKind.ModbusTcpClient;

    public static string GetInstanceDbDataType(LadderElementKind kind) => kind switch
    {
        LadderElementKind.CounterCTU or LadderElementKind.CounterCTD or LadderElementKind.CounterCTUD => "IEC_Counter",
        LadderElementKind.RTrig or LadderElementKind.FTrig => "IEC_Trig",
        LadderElementKind.CtrlPwm => "IEC_PWM",
        LadderElementKind.CtrlHsc => "IEC_HSC",
        LadderElementKind.PidCompact => "PID_Compact",
        LadderElementKind.ModbusCommLoad => "Modbus_Comm_Load",
        LadderElementKind.ModbusMaster => "Modbus_Master",
        LadderElementKind.ModbusTcpClient => "MB_CLIENT",
        _ => "IEC_Timer"
    };

    private static IReadOnlyList<PlcPinDefinition> BuildPinsForKind(LadderElementKind kind) => kind switch
    {
        // =====================================================================
        // Cấu trúc đồ thị
        // =====================================================================
        LadderElementKind.BranchJunction => [FlowInReq, FlowOut],
        LadderElementKind.OpenBranchStub => [FlowInReq, FlowOut],
        LadderElementKind.EmptyBox => [FlowEnReq, FlowEno],

        // =====================================================================
        // NHÓM 1: Bit logic operations
        // =====================================================================
        LadderElementKind.ContactNO or LadderElementKind.ContactNC or LadderElementKind.InvertRLO or
        LadderElementKind.CoilOut or LadderElementKind.CoilNegate or LadderElementKind.CoilSet or LadderElementKind.CoilReset or
        LadderElementKind.PTrig or LadderElementKind.NTrig =>
            [FlowInReq, FlowOut],

        LadderElementKind.EdgePositive or LadderElementKind.EdgeNegative or
        LadderElementKind.CoilEdgePositive or LadderElementKind.CoilEdgeNegative =>
            [FlowInReq, FlowOut, ValOut(PlcPinNames.MBit, "Bool", required: false)],

        LadderElementKind.SetBitField or LadderElementKind.ResetBitField =>
            [FlowInReq, FlowOut, ValIn(PlcPinNames.N, "Int", required: true)],

        // RS: R, S1 -> Q (Ưu tiên Set)
        LadderElementKind.FlipFlopRS =>
            [BoolFlowIn(PlcPinNames.R, required: false), BoolFlowIn(PlcPinNames.S1, required: false), FlowQ],

        // SR: S, R1 -> Q (Ưu tiên Reset)
        LadderElementKind.FlipFlopSR =>
            [BoolFlowIn(PlcPinNames.S, required: false), BoolFlowIn(PlcPinNames.R1, required: false), FlowQ],

        LadderElementKind.RTrig or LadderElementKind.FTrig =>
            [BoolFlowIn(PlcPinNames.Clk, required: true, allowDirectOperand: true), FlowQ],

        // =====================================================================
        // NHÓM 2: Timer operations (TON, TOF, TP, TONR + Timer Coils)
        // =====================================================================
        LadderElementKind.TimerTON or LadderElementKind.TimerTOF or LadderElementKind.TimerTP =>
            [BoolFlowIn(PlcPinNames.In, required: true, allowDirectOperand: true), ValIn(PlcPinNames.Pt, "Time", required: true), FlowQ, ValOut(PlcPinNames.Et, "Time", required: false)],

        LadderElementKind.TimerTONR =>
            [BoolFlowIn(PlcPinNames.In, required: true, allowDirectOperand: true), BoolFlowIn(PlcPinNames.R, required: false), ValIn(PlcPinNames.Pt, "Time", required: true), FlowQ, ValOut(PlcPinNames.Et, "Time", required: false)],

        LadderElementKind.CoilTON or LadderElementKind.CoilTOF or LadderElementKind.CoilTP or LadderElementKind.CoilTONR or LadderElementKind.CoilPT =>
            [FlowInReq, ValIn(PlcPinNames.Pt, "Time", required: true), FlowOut],

        LadderElementKind.CoilRT =>
            [FlowInReq, FlowOut],

        // =====================================================================
        // NHÓM 3: Counter operations (CTU, CTD, CTUD)
        // =====================================================================
        LadderElementKind.CounterCTU =>
            [BoolFlowIn(PlcPinNames.Cu, required: true, allowDirectOperand: true), BoolFlowIn(PlcPinNames.R, required: false), ValIn(PlcPinNames.Pv, "Int", required: true), FlowQ, ValOut(PlcPinNames.Cv, "Int", required: false)],

        LadderElementKind.CounterCTD =>
            [BoolFlowIn(PlcPinNames.Cd, required: true, allowDirectOperand: true), BoolFlowIn(PlcPinNames.Ld, required: false), ValIn(PlcPinNames.Pv, "Int", required: true), FlowQ, ValOut(PlcPinNames.Cv, "Int", required: false)],

        LadderElementKind.CounterCTUD =>
            [
                BoolFlowIn(PlcPinNames.Cu, required: false),
                BoolFlowIn(PlcPinNames.Cd, required: false),
                BoolFlowIn(PlcPinNames.R, required: false),
                BoolFlowIn(PlcPinNames.Ld, required: false),
                ValIn(PlcPinNames.Pv, "Int", required: true),
                BoolFlowOut(PlcPinNames.Qu),
                BoolFlowOut(PlcPinNames.Qd),
                ValOut(PlcPinNames.Cv, "Int", required: false)
            ],

        // =====================================================================
        // NHÓM 4: Comparator operations (EN -> ENO, IN1, IN2)
        // =====================================================================
        LadderElementKind.CmpEqual or LadderElementKind.CmpNotEqual or
        LadderElementKind.CmpGreaterOrEqual or LadderElementKind.CmpLessOrEqual or
        LadderElementKind.CmpGreater or LadderElementKind.CmpLess =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "Int"), ValIn(PlcPinNames.In2, "Int"), FlowEno],

        LadderElementKind.InRange or LadderElementKind.OutRange =>
            [FlowEnReq, ValIn(PlcPinNames.Val, "Int"), ValIn(PlcPinNames.Min, "Int"), ValIn(PlcPinNames.Max, "Int"), FlowEno],

        LadderElementKind.CheckOk or LadderElementKind.CheckNotOk =>
            [FlowEnReq, FlowEno],

        LadderElementKind.VarEqType or LadderElementKind.VarNeType or
        LadderElementKind.VarEqElemType or LadderElementKind.VarNeElemType =>
            [FlowEnReq, ValIn(PlcPinNames.Src1, "Variant"), ValIn(PlcPinNames.Src2, "Variant"), FlowEno],

        LadderElementKind.VarIsNull or LadderElementKind.VarNotNull or LadderElementKind.VarIsArray =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Variant"), FlowEno],

        LadderElementKind.VarEqTypeOfDb or LadderElementKind.VarNeTypeOfDb =>
            [FlowEnReq, ValIn(PlcPinNames.Db, "DB"), ValIn(PlcPinNames.Type, "String"), FlowEno],

        // =====================================================================
        // NHÓM 5: Math functions (EN -> ENO)
        // =====================================================================
        LadderElementKind.Calculate =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "Real"), ValIn(PlcPinNames.In2, "Real", required: false), FlowEno, ValOut(PlcPinNames.Out, "Real")],

        LadderElementKind.MathAdd or LadderElementKind.MathSub or LadderElementKind.MathMul or
        LadderElementKind.MathDiv or LadderElementKind.MathMod or LadderElementKind.MathMin or
        LadderElementKind.MathMax or LadderElementKind.MathExpt =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "Int"), ValIn(PlcPinNames.In2, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.MathLimit =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Int"), ValIn(PlcPinNames.Mn, "Int"), ValIn(PlcPinNames.Mx, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.MathInc or LadderElementKind.MathDec =>
            [FlowEnReq, FlowEno, ValInOut(PlcPinNames.InOut, "Int")],

        LadderElementKind.MathNeg or LadderElementKind.MathAbs or LadderElementKind.MathSqr or
        LadderElementKind.MathSqrt or LadderElementKind.MathLn or LadderElementKind.MathExp or
        LadderElementKind.MathFrac or LadderElementKind.MathSin or LadderElementKind.MathCos or
        LadderElementKind.MathTan or LadderElementKind.MathAsin or LadderElementKind.MathAcos or LadderElementKind.MathAtan =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Real"), FlowEno, ValOut(PlcPinNames.Out, "Real")],

        // =====================================================================
        // NHÓM 6: Move operations (EN -> ENO)
        // =====================================================================
        LadderElementKind.Move =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Int"), FlowEno, ValOut(PlcPinNames.Out1, "Int")],

        LadderElementKind.Swap or LadderElementKind.CountOfElements =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Word"), FlowEno, ValOut(PlcPinNames.Out, "Word")],

        LadderElementKind.VariantGet or LadderElementKind.VariantPut =>
            [FlowEnReq, ValIn(PlcPinNames.Src, "Variant"), FlowEno, ValOut(PlcPinNames.Dst, "Variant")],

        LadderElementKind.MoveBlk or LadderElementKind.UMoveBlk or
        LadderElementKind.FillBlk or LadderElementKind.UFillBlk or
        LadderElementKind.Scatter or LadderElementKind.ScatterBlk or
        LadderElementKind.Gather or LadderElementKind.GatherBlk =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Word"), ValIn(PlcPinNames.Count, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Word")],

        LadderElementKind.MoveBlkVariant or LadderElementKind.Serialize or LadderElementKind.Deserialize =>
            [FlowEnReq, ValIn(PlcPinNames.Src, "Word"), ValIn(PlcPinNames.Count, "Int"), FlowEno, ValOut(PlcPinNames.Dest, "Word")],

        LadderElementKind.LowerBound or LadderElementKind.UpperBound =>
            [FlowEnReq, ValIn(PlcPinNames.Arr, "Word"), ValIn(PlcPinNames.Dim, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.FieldRead =>
            [FlowEnReq, ValIn(PlcPinNames.Base, "Word"), ValIn(PlcPinNames.Index, "Int"), FlowEno, ValOut(PlcPinNames.Value, "Word")],

        LadderElementKind.FieldWrite =>
            [FlowEnReq, ValIn(PlcPinNames.Value, "Word"), ValIn(PlcPinNames.Index, "Int"), FlowEno, ValOut(PlcPinNames.Base, "Word")],

        // =====================================================================
        // NHÓM 7: Conversion operations (EN -> ENO)
        // =====================================================================
        LadderElementKind.Convert or LadderElementKind.Round or LadderElementKind.Ceil or
        LadderElementKind.Floor or LadderElementKind.Trunc =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Real"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.NormX or LadderElementKind.ScaleX =>
            [FlowEnReq, ValIn(PlcPinNames.Value, "Int"), ValIn(PlcPinNames.Min, "Int"), ValIn(PlcPinNames.Max, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Real")],

        // =====================================================================
        // NHÓM 8: Program control & Runtime control
        // =====================================================================
        LadderElementKind.Jump or LadderElementKind.JumpNot or LadderElementKind.Label or LadderElementKind.Return =>
            [FlowInReq, FlowOut],

        LadderElementKind.JumpList =>
            [FlowEnReq, ValIn(PlcPinNames.K, "Int"), FlowEno],

        LadderElementKind.Switch =>
            [FlowEnReq, ValIn(PlcPinNames.K, "Int"), ValIn(PlcPinNames.Match, "String"), FlowEno],

        LadderElementKind.ReTrigr or LadderElementKind.StopCpu =>
            [FlowEnReq, FlowEno],

        LadderElementKind.EndisPw =>
            [FlowEnReq, ValIn(PlcPinNames.PwEn, "Int"), FlowEno, ValOut(PlcPinNames.Ret, "Int")],

        LadderElementKind.GetError =>
            [FlowEnReq, FlowEno, ValOut(PlcPinNames.Error, "Word")],

        LadderElementKind.GetErrId =>
            [FlowEnReq, FlowEno, ValOut(PlcPinNames.Id, "Word")],

        LadderElementKind.RuntimeMeasure =>
            [FlowEnReq, ValInOut(PlcPinNames.Mem, "Real"), FlowEno, ValOut(PlcPinNames.Out, "Real")],

        // =====================================================================
        // NHÓM 9: Word logic operations (EN -> ENO)
        // =====================================================================
        LadderElementKind.WordAnd or LadderElementKind.WordOr or LadderElementKind.WordXor =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "Word"), ValIn(PlcPinNames.In2, "Word"), FlowEno, ValOut(PlcPinNames.Out, "Word")],

        LadderElementKind.WordInvert or LadderElementKind.WordDeco or LadderElementKind.WordEnco =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Word"), FlowEno, ValOut(PlcPinNames.Out, "Word")],

        LadderElementKind.WordSel =>
            [FlowEnReq, BoolFlowIn(PlcPinNames.G, required: false), ValIn(PlcPinNames.In0, "Int"), ValIn(PlcPinNames.In1, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.WordMux =>
            [FlowEnReq, ValIn(PlcPinNames.K, "Int"), ValIn(PlcPinNames.In0, "Int"), ValIn(PlcPinNames.In1, "Int"), ValIn(PlcPinNames.Else, "Int", required: false), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.WordDemux =>
            [FlowEnReq, ValIn(PlcPinNames.K, "Int"), ValIn(PlcPinNames.In, "Int"), FlowEno, ValOut(PlcPinNames.Out0, "Int"), ValOut(PlcPinNames.Out1, "Int", required: false), ValOut(PlcPinNames.Out2, "Int", required: false)],

        // =====================================================================
        // NHÓM 10: Shift and rotate (EN -> ENO)
        // =====================================================================
        LadderElementKind.ShiftRight or LadderElementKind.ShiftLeft or
        LadderElementKind.RotateRight or LadderElementKind.RotateLeft =>
            [FlowEnReq, ValIn(PlcPinNames.In, "Word"), ValIn(PlcPinNames.N, "Int"), FlowEno, ValOut(PlcPinNames.Out, "Word")],

        // =====================================================================
        // NHÓM 11: Extended (Date/Time, String + Char, CALL)
        // =====================================================================
        LadderElementKind.ReadSysTime or LadderElementKind.ReadLocTime =>
            [FlowEnReq, FlowEno, ValOut(PlcPinNames.Out, "DTL")],

        LadderElementKind.TimeAdd or LadderElementKind.TimeSub or LadderElementKind.TimeDiff =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "Time"), ValIn(PlcPinNames.In2, "Time"), FlowEno, ValOut(PlcPinNames.Out, "Time")],

        LadderElementKind.TimeConv or LadderElementKind.StringConv or LadderElementKind.StringLen =>
            [FlowEnReq, ValIn(PlcPinNames.In, "String"), FlowEno, ValOut(PlcPinNames.Out, "Int")],

        LadderElementKind.StringConcat or LadderElementKind.StringFind =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "String"), ValIn(PlcPinNames.In2, "String"), FlowEno, ValOut(PlcPinNames.Out, "String")],

        LadderElementKind.StringLeft or LadderElementKind.StringRight =>
            [FlowEnReq, ValIn(PlcPinNames.In, "String"), ValIn(PlcPinNames.L, "Int"), FlowEno, ValOut(PlcPinNames.Out, "String")],

        LadderElementKind.StringMid or LadderElementKind.StringDelete =>
            [FlowEnReq, ValIn(PlcPinNames.In, "String"), ValIn(PlcPinNames.L, "Int"), ValIn(PlcPinNames.P, "Int"), FlowEno, ValOut(PlcPinNames.Out, "String")],

        LadderElementKind.StringInsert =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "String"), ValIn(PlcPinNames.In2, "String"), ValIn(PlcPinNames.P, "Int"), FlowEno, ValOut(PlcPinNames.Out, "String")],

        LadderElementKind.StringReplace =>
            [FlowEnReq, ValIn(PlcPinNames.In1, "String"), ValIn(PlcPinNames.In2, "String"), ValIn(PlcPinNames.LP, "String"), FlowEno, ValOut(PlcPinNames.Out, "String")],

        LadderElementKind.CallBlock =>
            [FlowEnReq, ValIn(PlcPinNames.Db, "DB", required: false), FlowEno],

        // =====================================================================
        // NHÓM 12: Technology (PWM, HSC, PID_Compact)
        // =====================================================================
        LadderElementKind.CtrlPwm =>
            [FlowEnReq, ValIn(PlcPinNames.Pwm, "Int"), BoolFlowIn(PlcPinNames.Enable, required: false), ValIn(PlcPinNames.Freq, "Real", required: false), FlowEno, ValOut(PlcPinNames.Status, "Word")],

        LadderElementKind.CtrlHsc =>
            [FlowEnReq, ValIn(PlcPinNames.Hsc, "Int"), ValIn(PlcPinNames.NewCv, "DInt", required: false), ValIn(PlcPinNames.DirRv, "String", required: false), FlowEno, ValOut(PlcPinNames.Status, "Word")],

        LadderElementKind.PidCompact =>
            [FlowEnReq, ValIn(PlcPinNames.Setpoint, "Real"), ValIn(PlcPinNames.Input, "Real"), ValIn(PlcPinNames.Gains, "String", required: false), FlowEno, ValOut(PlcPinNames.Output, "Real")],

        // =====================================================================
        // NHÓM 13: Communication (Modbus RTU / TCP)
        // =====================================================================
        LadderElementKind.ModbusCommLoad =>
            [FlowEnReq, ValIn(PlcPinNames.Port, "Int"), ValIn(PlcPinNames.Baud, "DInt"), ValIn(PlcPinNames.Parity, "Int", required: false), FlowEno, ValOut(PlcPinNames.Status, "Word")],

        LadderElementKind.ModbusMaster =>
            [FlowEnReq, ValIn(PlcPinNames.MbAddr, "Int"), ValIn(PlcPinNames.Mode, "Int"), ValIn(PlcPinNames.AddrLen, "String"), FlowEno, ValOut(PlcPinNames.DataPtr, "Word")],

        LadderElementKind.ModbusTcpClient =>
            [FlowEnReq, ValIn(PlcPinNames.UnitId, "Int"), ValIn(PlcPinNames.MbMode, "Int"), ValIn(PlcPinNames.AddrLen, "String"), FlowEno, ValOut(PlcPinNames.DataPtr, "Word")],

        _ => [FlowEnReq, FlowEno]
    };
}
