namespace WiringSim.Models.Schematic;

/// <summary>
/// Phân nhóm 3 danh mục ký hiệu IEC 60617 trên thanh thư viện Mạch nguyên lý
/// (tách biệt hoàn toàn khỏi PLC).
/// </summary>
public enum SchematicSymbolCategory
{
    PowerAndProtection = 0,
    ControlContacts = 1,
    CoilsAndLoads = 2
}

/// <summary>
/// Bộ ký hiệu chuẩn IEC 60617 phục vụ mạch điện dân dụng và công nghiệp truyền thống.
/// </summary>
public enum SchematicSymbolType
{
    // 1. NGUỒN & BẢO VỆ
    PowerRailL1,
    PowerRailL2,
    PowerRailL3,
    PowerRailN,
    PowerRailPE,
    PowerRailDcPlus,
    PowerRailDcMinus,
    Fuse,
    Mcb1P,
    Mcb2P,
    Mcb3P,
    ThermalElement3P,

    // 2. TIẾP ĐIỂM ĐIỀU KHIỂN & ĐÓNG CẮT
    PushButtonNO,
    PushButtonNC,
    EmergencyStopNC,
    Switch1Way,
    Switch2Way,
    LimitSwitchNO,
    LimitSwitchNC,
    PowerContact3P,
    AuxContactNO,
    AuxContactNC,
    TimerContactOnDelayNO,
    TimerContactOnDelayNC,
    TimerContactOffDelayNO,
    TimerContactOffDelayNC,
    ThermalContactNC,
    ThermalContactNO,
    SensorContactNO,
    SensorContactNC,

    // 3. CUỘN HÚT & TẢI TIÊU THỤ
    ContactorCoil,
    TimerCoilOnDelay,
    TimerCoilOffDelay,
    PilotLight,
    Lamp,
    Voltmeter,
    Motor1P,
    Motor3P3Pin,
    Motor3P6Pin,

    // 4. NÚT RẼ NHÁNH CHỮ T (JUNCTION)
    JunctionDot
}
