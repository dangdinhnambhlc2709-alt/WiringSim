using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Core.Services;

namespace WiringSim.Models.Schematic;

public sealed record SchematicPaletteDescriptor(
    SchematicSymbolType SymbolType,
    SchematicSymbolCategory Category,
    string TitleKey,
    string BadgeText,
    string AccentHex)
{
    public string Title => LocalizationManager.Get(TitleKey);
}

/// <summary>
/// Một phương án ánh xạ chân (Terminal mapping) khi liên kết 1 SchematicSymbol với 1 ElectricalComponent cụ thể.
/// </summary>
public sealed record SchematicPinMappingPreset(
    string Label,
    IReadOnlyDictionary<string, string> PinIdToTerminalId);

/// <summary>
/// Cầu nối đồng bộ 2 chiều (Single Source of Truth) giữa ký hiệu IEC 60617 trên Mạch nguyên lý
/// và thiết bị vật lý gốc trên Mạch đi dây (loại trừ hoàn toàn PLC).
/// </summary>
public static class SchematicComponentLinkHelper
{
    public static IReadOnlyList<SchematicPaletteDescriptor> PaletteItems { get; } =
    [
        // 1. NGUỒN & BẢO VỆ
        new(SchematicSymbolType.PowerRailL1, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.L1", "L1", "#EF4444"),
        new(SchematicSymbolType.PowerRailL2, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.L2", "L2", "#EAB308"),
        new(SchematicSymbolType.PowerRailL3, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.L3", "L3", "#3B82F6"),
        new(SchematicSymbolType.PowerRailN, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.N", "N", "#64748B"),
        new(SchematicSymbolType.PowerRailPE, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.PE", "PE", "#22C55E"),
        new(SchematicSymbolType.PowerRailDcPlus, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.DcPlus", "+24V", "#DC2626"),
        new(SchematicSymbolType.PowerRailDcMinus, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.DcMinus", "0V", "#475569"),
        new(SchematicSymbolType.Fuse, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Fuse", "FU", "#F59E0B"),
        new(SchematicSymbolType.Mcb1P, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Mcb1P", "QF 1P", "#0EA5E9"),
        new(SchematicSymbolType.Mcb2P, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Mcb2P", "QF 1P+N", "#0284C7"),
        new(SchematicSymbolType.Mcb3P, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Mcb3P", "QF 3P", "#0369A1"),
        new(SchematicSymbolType.ThermalElement3P, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Thermal3P", "RN 3P", "#FB923C"),

        // 2. TIẾP ĐIỂM ĐIỀU KHIỂN
        new(SchematicSymbolType.PushButtonNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.PbNo", "SB NO", "#22C55E"),
        new(SchematicSymbolType.PushButtonNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.PbNc", "SB NC", "#EF4444"),
        new(SchematicSymbolType.EmergencyStopNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.EStop", "E-STOP", "#DC2626"),
        new(SchematicSymbolType.Switch1Way, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.Sw1W", "S 1W", "#14B8A6"),
        new(SchematicSymbolType.Switch2Way, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.Sw2W", "S 2W", "#0D9488"),
        new(SchematicSymbolType.LimitSwitchNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.LimitNo", "SQ NO", "#F97316"),
        new(SchematicSymbolType.LimitSwitchNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.LimitNc", "SQ NC", "#EA580C"),
        new(SchematicSymbolType.PowerContact3P, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.Km3P", "KM 3P", "#8B5CF6"),
        new(SchematicSymbolType.AuxContactNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.AuxNo", "NO", "#A855F7"),
        new(SchematicSymbolType.AuxContactNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.AuxNc", "NC", "#C084FC"),
        new(SchematicSymbolType.TimerContactOnDelayNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.TonNo", "TON NO", "#D946EF"),
        new(SchematicSymbolType.TimerContactOnDelayNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.TonNc", "TON NC", "#E879F9"),
        new(SchematicSymbolType.TimerContactOffDelayNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.ToffNo", "TOF NO", "#C026D3"),
        new(SchematicSymbolType.TimerContactOffDelayNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.ToffNc", "TOF NC", "#A21CAF"),
        new(SchematicSymbolType.ThermalContactNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.RnNc", "RN 95-96", "#FB923C"),
        new(SchematicSymbolType.ThermalContactNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.RnNo", "RN 97-98", "#F97316"),
        new(SchematicSymbolType.SensorContactNO, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.SensNo", "B NO", "#06B6D4"),
        new(SchematicSymbolType.SensorContactNC, SchematicSymbolCategory.ControlContacts, "Str.Sch.Sym.SensNc", "B NC", "#0891B2"),

        // 3. CUỘN HÚT & TẢI
        new(SchematicSymbolType.ContactorCoil, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Coil", "KM/K", "#8B5CF6"),
        new(SchematicSymbolType.TimerCoilOnDelay, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.TimerOn", "KT ON", "#D946EF"),
        new(SchematicSymbolType.TimerCoilOffDelay, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.TimerOff", "KT OFF", "#C026D3"),
        new(SchematicSymbolType.PilotLight, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Pilot", "H", "#22C55E"),
        new(SchematicSymbolType.Lamp, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Lamp", "EL", "#EAB308"),
        new(SchematicSymbolType.Voltmeter, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Voltmeter", "PV", "#3B82F6"),
        new(SchematicSymbolType.Motor1P, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Motor1P", "M 1~", "#38BDF8"),
        new(SchematicSymbolType.Motor3P3Pin, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Motor3P", "M 3~", "#06B6D4"),
        new(SchematicSymbolType.Motor3P6Pin, SchematicSymbolCategory.CoilsAndLoads, "Str.Sch.Sym.Motor6P", "M 6P", "#0891B2"),
        new(SchematicSymbolType.JunctionDot, SchematicSymbolCategory.PowerAndProtection, "Str.Sch.Sym.Junction", "● T", "#94A3B8")
    ];

    public static ElectricalComponent? ResolveComponent(SchematicSymbol symbol, IReadOnlyList<ElectricalComponent> components)
    {
        if (symbol.IsJunction || string.IsNullOrWhiteSpace(symbol.LinkedComponentId))
            return null;

        for (int i = 0; i < components.Count; i++)
        {
            if (string.Equals(components[i].Id, symbol.LinkedComponentId, StringComparison.OrdinalIgnoreCase))
                return components[i];
        }
        return null;
    }

    public static Terminal? ResolveTerminal(SchematicPin pin, IReadOnlyList<ElectricalComponent> components)
    {
        if (pin.Owner.IsJunction || string.IsNullOrWhiteSpace(pin.LinkedTerminalId))
            return null;

        var comp = ResolveComponent(pin.Owner, components);
        return comp?.GetTerminal(pin.LinkedTerminalId!);
    }

    /// <summary>
    /// Lọc danh sách thiết bị thực tế tương thích trên mạch đi dây (tuyệt đối loại bỏ PLC và Junction).
    /// </summary>
    public static List<ElectricalComponent> GetCompatibleComponents(
        SchematicSymbolType type,
        IReadOnlyList<ElectricalComponent> components)
    {
        var result = new List<ElectricalComponent>();
        foreach (var comp in components)
        {
            if (comp is PlcControllerComponent or WireJunctionComponent)
                continue;

            if (GetPinMappingPresets(type, comp).Count > 0)
                result.Add(comp);
        }
        return result;
    }

    /// <summary>
    /// Trả về danh sách các phương án ánh xạ chân hợp lệ giữa 1 loại ký hiệu IEC và 1 thiết bị thực tế.
    /// </summary>
    public static List<SchematicPinMappingPreset> GetPinMappingPresets(SchematicSymbolType type, ElectricalComponent comp)
    {
        var list = new List<SchematicPinMappingPreset>();
        if (comp is PlcControllerComponent or WireJunctionComponent)
            return list;

        switch (type)
        {
            case SchematicSymbolType.PowerRailL1:
                if (comp is Ac3PhaseSourceComponent ac3L1)
                    list.Add(Map1("L1", ac3L1.L1Terminal));
                else if (comp is Ac1PhaseSourceComponent ac1L)
                    list.Add(Map1("L (220V)", ac1L.LineTerminal));
                break;

            case SchematicSymbolType.PowerRailL2:
                if (comp is Ac3PhaseSourceComponent ac3L2)
                    list.Add(Map1("L2", ac3L2.L2Terminal));
                break;

            case SchematicSymbolType.PowerRailL3:
                if (comp is Ac3PhaseSourceComponent ac3L3)
                    list.Add(Map1("L3", ac3L3.L3Terminal));
                break;

            case SchematicSymbolType.PowerRailN:
                if (comp is Ac3PhaseSourceComponent ac3N)
                    list.Add(Map1("N", ac3N.NeutralTerminal));
                else if (comp is Ac1PhaseSourceComponent ac1N)
                    list.Add(Map1("N", ac1N.NeutralTerminal));
                break;

            case SchematicSymbolType.PowerRailPE:
                if (comp is Ac3PhaseSourceComponent ac3Pe)
                    list.Add(Map1("PE", ac3Pe.PeTerminal));
                break;

            case SchematicSymbolType.PowerRailDcPlus:
                if (comp is DcSourceComponent dcP)
                    list.Add(Map1("+V", dcP.PlusTerminal));
                break;

            case SchematicSymbolType.PowerRailDcMinus:
                if (comp is DcSourceComponent dcM)
                    list.Add(Map1("-V (0V)", dcM.MinusTerminal));
                break;

            case SchematicSymbolType.Fuse:
                if (comp is FuseComponent fuse)
                    list.Add(Map2("1 - 2", fuse.In1, fuse.Out2));
                break;

            case SchematicSymbolType.Mcb1P:
                if (comp is Mcb1PhaseComponent m1)
                {
                    list.Add(Map2("1 - 2 (L)", m1.In1, m1.Out2));
                    list.Add(Map2("3 - 4 (N)", m1.In3, m1.Out4));
                }
                break;

            case SchematicSymbolType.Mcb2P:
                if (comp is Mcb1PhaseComponent m2)
                    list.Add(Map4("1-2 & 3-4 (1P+N)", m2.In1, m2.Out2, m2.In3, m2.Out4));
                else if (comp is KnifeSwitchComponent kn2 && kn2.SwitchKind == KnifeSwitchKind.SinglePhase2Pole)
                    list.Add(Map4("1-2 & 3-4", kn2.TopInputs[0], kn2.BottomTerminals[0], kn2.TopInputs[1], kn2.BottomTerminals[1]));
                break;

            case SchematicSymbolType.Mcb3P:
                if (comp is Mcb3PhaseComponent m3)
                    list.Add(Map6("1-2 / 3-4 / 5-6", m3.In1, m3.Out2, m3.In3, m3.Out4, m3.In5, m3.Out6));
                else if (comp is MccbComponent mccb)
                    list.Add(Map6("1-2 / 3-4 / 5-6", mccb.In1, mccb.Out2, mccb.In3, mccb.Out4, mccb.In5, mccb.Out6));
                else if (comp is KnifeSwitchComponent kn3 && kn3.SwitchKind == KnifeSwitchKind.ThreePhase3Pole)
                    list.Add(Map6("1-2 / 3-4 / 5-6", kn3.TopInputs[0], kn3.BottomTerminals[0], kn3.TopInputs[1], kn3.BottomTerminals[1], kn3.TopInputs[2], kn3.BottomTerminals[2]));
                break;

            case SchematicSymbolType.ThermalElement3P:
                if (comp is ThermalOverloadRelayComponent rn3)
                    list.Add(Map6("L1-T1 / L2-T2 / L3-T3", rn3.L1In, rn3.T1Out, rn3.L2In, rn3.T2Out, rn3.L3In, rn3.T3Out));
                break;

            case SchematicSymbolType.PushButtonNO:
                if (comp is PushButtonComponent pbNo && pbNo.NoIn3 is not null && pbNo.NoOut4 is not null)
                    list.Add(Map2($"{pbNo.NoIn3.Id} - {pbNo.NoOut4.Id} (NO)", pbNo.NoIn3, pbNo.NoOut4));
                else if (comp is IlluminatedPushButtonComponent ipbNo)
                    list.Add(Map2("23 - 24 (NO)", ipbNo.No23, ipbNo.No24));
                break;

            case SchematicSymbolType.PushButtonNC:
                if (comp is PushButtonComponent pbNc && pbNc.NcIn1 is not null && pbNc.NcOut2 is not null)
                    list.Add(Map2($"{pbNc.NcIn1.Id} - {pbNc.NcOut2.Id} (NC)", pbNc.NcIn1, pbNc.NcOut2));
                else if (comp is IlluminatedPushButtonComponent ipbNc)
                    list.Add(Map2("11 - 12 (NC)", ipbNc.Nc11, ipbNc.Nc12));
                break;

            case SchematicSymbolType.EmergencyStopNC:
                if (comp is EmergencyStopComponent es)
                {
                    list.Add(Map2("11 - 12 (NC)", es.Nc11, es.Nc12));
                    if (es.ContactConfig == EmergencyStopContactConfig.Dual2NC && es.SecondTop is not null && es.SecondBot is not null)
                        list.Add(Map2($"{es.SecondTop.Id} - {es.SecondBot.Id} (NC)", es.SecondTop, es.SecondBot));
                }
                break;

            case SchematicSymbolType.Switch1Way:
                if (comp is SwitchComponent sw1 && sw1.SwitchKind == SwitchKind.OneWay_1_2)
                    list.Add(Map2("1 - 2", sw1.Term1, sw1.Term2));
                break;

            case SchematicSymbolType.Switch2Way:
                if (comp is SwitchComponent sw2 && sw2.SwitchKind is SwitchKind.TwoWay_Staircase or SwitchKind.Rotary3Pos_1_0_2 &&
                    sw2.ComOrInTerminal is not null && sw2.Out1Terminal is not null && sw2.Out2Terminal is not null)
                {
                    list.Add(new SchematicPinMappingPreset("COM - L1 - L2", new Dictionary<string, string>
                    {
                        ["COM"] = sw2.ComOrInTerminal.Id,
                        ["1"] = sw2.Out1Terminal.Id,
                        ["2"] = sw2.Out2Terminal.Id
                    }));
                }
                break;

            case SchematicSymbolType.LimitSwitchNO:
                if (comp is LimitSwitchComponent lsNo)
                    list.Add(Map2("3 - 4 (NO)", lsNo.No3, lsNo.No4));
                else if (comp is MicroSwitchComponent msNo)
                    list.Add(Map2("C - NO", msNo.PinCom, msNo.PinNo));
                break;

            case SchematicSymbolType.LimitSwitchNC:
                if (comp is LimitSwitchComponent lsNc)
                    list.Add(Map2("1 - 2 (NC)", lsNc.Nc1, lsNc.Nc2));
                else if (comp is MicroSwitchComponent msNc)
                    list.Add(Map2("C - NC", msNc.PinCom, msNc.PinNc));
                break;

            case SchematicSymbolType.PowerContact3P:
                if (comp is ContactorComponent kmP)
                    list.Add(Map6("L1-T1 / L2-T2 / L3-T3", kmP.L1In, kmP.T1Out, kmP.L2In, kmP.T2Out, kmP.L3In, kmP.T3Out));
                break;

            case SchematicSymbolType.AuxContactNO:
                if (comp is ContactorComponent kmNo && kmNo.No13 is not null && kmNo.No14 is not null)
                    list.Add(Map2("13 - 14 (NO)", kmNo.No13, kmNo.No14));
                else if (comp is IntermediateRelayComponent relNo)
                {
                    for (int i = 0; i < relNo.Poles.Count; i++)
                    {
                        var p = relNo.Poles[i];
                        list.Add(Map2($"Pole {i + 1}: {p.Com.Id} - {p.No.Id} (NO)", p.Com, p.No));
                    }
                }
                break;

            case SchematicSymbolType.AuxContactNC:
                if (comp is ContactorComponent kmNc && kmNc.Nc21 is not null && kmNc.Nc22 is not null)
                    list.Add(Map2("21 - 22 (NC)", kmNc.Nc21, kmNc.Nc22));
                else if (comp is IntermediateRelayComponent relNc)
                {
                    for (int i = 0; i < relNc.Poles.Count; i++)
                    {
                        var p = relNc.Poles[i];
                        list.Add(Map2($"Pole {i + 1}: {p.Com.Id} - {p.Nc.Id} (NC)", p.Com, p.Nc));
                    }
                }
                break;

            case SchematicSymbolType.TimerContactOnDelayNO:
            case SchematicSymbolType.TimerContactOffDelayNO:
                if (comp is TimerOnDelayComponent tmNo)
                {
                    list.Add(Map2($"{tmNo.TimedCom.Id} - {tmNo.TimedNoOrDelta.Id} (NO)", tmNo.TimedCom, tmNo.TimedNoOrDelta));
                    if (tmNo.InstCom is not null && tmNo.InstNo is not null)
                        list.Add(Map2($"{tmNo.InstCom.Id} - {tmNo.InstNo.Id} (Inst NO)", tmNo.InstCom, tmNo.InstNo));
                }
                else if (comp is RotaryTimerAh3Component ahNo)
                {
                    list.Add(Map2($"{ahNo.TimedCom8.Id} - {ahNo.TimedNo6.Id} (NO)", ahNo.TimedCom8, ahNo.TimedNo6));
                }
                break;

            case SchematicSymbolType.TimerContactOnDelayNC:
            case SchematicSymbolType.TimerContactOffDelayNC:
                if (comp is TimerOnDelayComponent tmNc)
                {
                    list.Add(Map2($"{tmNc.TimedCom.Id} - {tmNc.TimedNcOrStar.Id} (NC)", tmNc.TimedCom, tmNc.TimedNcOrStar));
                    if (tmNc.InstCom is not null && tmNc.InstNc is not null)
                        list.Add(Map2($"{tmNc.InstCom.Id} - {tmNc.InstNc.Id} (Inst NC)", tmNc.InstCom, tmNc.InstNc));
                }
                else if (comp is RotaryTimerAh3Component ahNc)
                {
                    list.Add(Map2($"{ahNc.TimedCom8.Id} - {ahNc.TimedNc5.Id} (NC)", ahNc.TimedCom8, ahNc.TimedNc5));
                }
                break;

            case SchematicSymbolType.ThermalContactNC:
                if (comp is ThermalOverloadRelayComponent rnNc)
                    list.Add(Map2("95 - 96 (NC)", rnNc.Nc95, rnNc.Nc96));
                else if (comp is ThermalSwitchComponent tsNc)
                    list.Add(Map2("1 - 2 (NC)", tsNc.Pin1, tsNc.Pin2));
                break;

            case SchematicSymbolType.ThermalContactNO:
                if (comp is ThermalOverloadRelayComponent rnNo)
                    list.Add(Map2("97 - 98 (NO)", rnNo.No97, rnNo.No98));
                break;

            case SchematicSymbolType.SensorContactNO:
            case SchematicSymbolType.SensorContactNC:
                if (comp is IndustrialSensorComponent sens)
                {
                    if (sens.IsTwoWireMode)
                        list.Add(Map2($"{sens.BnPlus.Id} - {sens.BuMinus.Id} (2-Wire)", sens.BnPlus, sens.BuMinus));
                    else if (sens.BkOut1 is not null)
                        list.Add(Map2($"{sens.BnPlus.Id} - {sens.BkOut1.Id} (OUT1)", sens.BnPlus, sens.BkOut1));
                }
                else if (comp is CylinderReedSwitchComponent reed)
                    list.Add(Map2($"{reed.PinPositiveOrLine.Id} - {reed.PinNegativeOrLoad.Id}", reed.PinPositiveOrLine, reed.PinNegativeOrLoad));
                else if (comp is FloatSwitchComponent fl)
                    list.Add(Map2("COM - OUT", fl.PinCom, fl.PinOut));
                break;

            case SchematicSymbolType.ContactorCoil:
                if (comp is ContactorComponent kmC)
                    list.Add(Map2("A1 - A2", kmC.CoilA1, kmC.CoilA2));
                else if (comp is IntermediateRelayComponent relC)
                    list.Add(Map2("A1 - A2", relC.CoilA1, relC.CoilA2));
                break;

            case SchematicSymbolType.TimerCoilOnDelay:
            case SchematicSymbolType.TimerCoilOffDelay:
                if (comp is TimerOnDelayComponent tmC)
                    list.Add(Map2("A1 - A2", tmC.CoilA1, tmC.CoilA2));
                else if (comp is RotaryTimerAh3Component ahC)
                    list.Add(Map2($"{ahC.Power2.Id} - {ahC.Power7.Id}", ahC.Power2, ahC.Power7));
                break;

            case SchematicSymbolType.PilotLight:
                if (comp is PilotLightComponent pl)
                    list.Add(Map2("X1 - X2", pl.X1, pl.X2));
                else if (comp is IlluminatedPushButtonComponent ipbL)
                    list.Add(Map2("X1 - X2 (LED)", ipbL.LampX1, ipbL.LampX2));
                break;

            case SchematicSymbolType.Lamp:
                if (comp is ResidentialLampComponent lamp)
                    list.Add(Map2("L - N", lamp.LineTerminal, lamp.NeutralTerminal));
                else if (comp is PilotLightComponent pl2)
                    list.Add(Map2("X1 - X2", pl2.X1, pl2.X2));
                break;

            case SchematicSymbolType.Voltmeter:
                if (comp is VoltmeterComponent vm)
                    list.Add(Map2("V1 - V2", vm.V1, vm.V2));
                break;

            case SchematicSymbolType.Motor1P:
                if (comp is Motor1PhaseComponent m1p)
                {
                    list.Add(new SchematicPinMappingPreset("L - N", new Dictionary<string, string>
                    {
                        ["L"] = m1p.LineTerminal.Id,
                        ["N"] = m1p.NeutralTerminal.Id
                    }));
                }
                break;

            case SchematicSymbolType.Motor3P3Pin:
                if (comp is Motor3Phase3PinComponent m3p)
                {
                    list.Add(new SchematicPinMappingPreset("U1, V1, W1, PE", new Dictionary<string, string>
                    {
                        ["U1"] = m3p.U1.Id,
                        ["V1"] = m3p.V1.Id,
                        ["W1"] = m3p.W1.Id,
                        ["PE"] = m3p.Pe.Id
                    }));
                }
                break;

            case SchematicSymbolType.Motor3P6Pin:
                if (comp is Motor3Phase6PinComponent m6p)
                {
                    list.Add(new SchematicPinMappingPreset("U1, V1, W1 / U2, V2, W2 / PE", new Dictionary<string, string>
                    {
                        ["U1"] = m6p.U1.Id,
                        ["V1"] = m6p.V1.Id,
                        ["W1"] = m6p.W1.Id,
                        ["U2"] = m6p.U2.Id,
                        ["V2"] = m6p.V2.Id,
                        ["W2"] = m6p.W2.Id,
                        ["PE"] = m6p.Pe.Id
                    }));
                }
                break;
        }

        return list;
    }

    public static void ApplyLink(SchematicSymbol symbol, ElectricalComponent comp, SchematicPinMappingPreset preset)
    {
        symbol.LinkedComponentId = comp.Id;
        foreach (var pin in symbol.Pins)
        {
            if (preset.PinIdToTerminalId.TryGetValue(pin.Id, out string? termId))
                pin.LinkedTerminalId = termId;
        }
    }

    public static void ClearLink(SchematicSymbol symbol)
    {
        symbol.LinkedComponentId = null;
        foreach (var pin in symbol.Pins)
            pin.LinkedTerminalId = null;
    }

    /// <summary>
    /// Kiểm tra cặp tiếp điểm của ký hiệu IEC hiện đang đóng hay mở theo đúng trạng thái thực của thiết bị gốc.
    /// </summary>
    public static bool IsContactClosed(SchematicSymbol symbol, ElectricalComponent? linked)
    {
        if (linked is null)
        {
            // Giá trị mặc định trực quan khi chưa liên kết
            return symbol.SymbolType is
                SchematicSymbolType.PushButtonNC or
                SchematicSymbolType.EmergencyStopNC or
                SchematicSymbolType.LimitSwitchNC or
                SchematicSymbolType.AuxContactNC or
                SchematicSymbolType.TimerContactOnDelayNC or
                SchematicSymbolType.TimerContactOffDelayNC or
                SchematicSymbolType.ThermalContactNC or
                SchematicSymbolType.SensorContactNC or
                SchematicSymbolType.Fuse or
                SchematicSymbolType.ThermalElement3P;
        }

        if (symbol.SymbolType == SchematicSymbolType.Fuse && linked is FuseComponent f)
            return !f.IsBlown;
        if (symbol.SymbolType is SchematicSymbolType.Mcb1P or SchematicSymbolType.Mcb2P or SchematicSymbolType.Mcb3P)
        {
            if (linked is ICircuitBreaker cb) return cb.IsOn && !cb.IsTripped;
            if (linked is KnifeSwitchComponent kn) return kn.Position == 1;
        }
        if (symbol.SymbolType == SchematicSymbolType.ThermalElement3P)
            return true;

        // Kiểm tra trực tiếp đường dẫn nội bộ giữa cặp chân đã ánh xạ (chính xác 100% với SimulationEngine!)
        if (symbol.Pins.Count >= 2 &&
            !string.IsNullOrWhiteSpace(symbol.Pins[0].LinkedTerminalId) &&
            !string.IsNullOrWhiteSpace(symbol.Pins[1].LinkedTerminalId))
        {
            var tA = linked.GetTerminal(symbol.Pins[0].LinkedTerminalId!);
            var tB = linked.GetTerminal(symbol.Pins[1].LinkedTerminalId!);
            if (tA is not null && tB is not null)
            {
                if (linked is ITwoWireSensorDevice tw && tw.IsTwoWireActiveMode)
                    return tw.WantsToConduct && !tw.IsDamaged;

                foreach (var path in linked.GetInternalConductivePaths())
                {
                    if ((path.TerminalA == tA && path.TerminalB == tB) ||
                        (path.TerminalA == tB && path.TerminalB == tA))
                        return true;
                }
                return false;
            }
        }

        return false;
    }

    /// <summary>
    /// Kiểm tra cuộn hút / tải tiêu thụ có đang có điện / hoạt động hay không.
    /// </summary>
    public static bool IsCoilOrLoadActive(SchematicSymbol symbol, ElectricalComponent? linked)
    {
        if (linked is null) return false;
        return linked switch
        {
            ContactorComponent km => km.IsCoilEnergized,
            IntermediateRelayComponent rel => rel.IsCoilEnergized,
            TimerOnDelayComponent tm => tm.IsCoilEnergized,
            RotaryTimerAh3Component ah => ah.IsCoilEnergized,
            PilotLightComponent pl => pl.IsLit,
            ResidentialLampComponent lamp => lamp.IsLit,
            IlluminatedPushButtonComponent ipb => ipb.IsLit,
            VoltmeterComponent vm => vm.MeasuredVoltage > 1.0,
            Motor1PhaseComponent m1 => m1.IsRunning,
            Motor3PhaseBaseComponent m3 => m3.RotationDirection != 0,
            ThermalOverloadRelayComponent rn => rn.IsTripped,
            _ => false
        };
    }

    public static bool IsInteractiveSymbol(SchematicSymbol symbol, ElectricalComponent? linked)
    {
        if (linked is null) return false;
        return linked is
            PushButtonComponent or
            IlluminatedPushButtonComponent or
            EmergencyStopComponent or
            SwitchComponent or
            LimitSwitchComponent or
            MicroSwitchComponent or
            IndustrialSensorComponent or
            CylinderReedSwitchComponent or
            FloatSwitchComponent or
            ICircuitBreaker or
            KnifeSwitchComponent or
            ThermalOverloadRelayComponent;
    }

    private static SchematicPinMappingPreset Map1(string label, Terminal t) =>
        new(label, new Dictionary<string, string> { ["P"] = t.Id });

    private static SchematicPinMappingPreset Map2(string label, Terminal t1, Terminal t2) =>
        new(label, new Dictionary<string, string> { ["1"] = t1.Id, ["2"] = t2.Id });

    private static SchematicPinMappingPreset Map4(string label, Terminal t1, Terminal b1, Terminal t2, Terminal b2) =>
        new(label, new Dictionary<string, string> { ["1"] = t1.Id, ["2"] = b1.Id, ["3"] = t2.Id, ["4"] = b2.Id });

    private static SchematicPinMappingPreset Map6(
        string label,
        Terminal t1, Terminal b1, Terminal t2, Terminal b2, Terminal t3, Terminal b3) =>
        new(label, new Dictionary<string, string>
        {
            ["1"] = t1.Id, ["2"] = b1.Id,
            ["3"] = t2.Id, ["4"] = b2.Id,
            ["5"] = t3.Id, ["6"] = b3.Id
        });
}
