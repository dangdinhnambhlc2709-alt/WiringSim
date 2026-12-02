using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Schematic;

namespace WiringSim.Models.Presets;

/// <summary>
/// Xây dựng Sơ đồ nguyên lý chuẩn IEC 60617 (chia rõ Mạch Động lực bên trái &amp; Mạch Điều khiển bên phải,
/// liên kết đầy đủ 100% theo Component.Id và đạt 100% Netlist Check) cho 4 mạch mẫu truyền thống không dùng PLC.
/// </summary>
public static class PresetSchematicBuilder
{
    public static (List<SchematicSymbol> Symbols, List<SchematicWire> Wires) BuildForPreset(
        string presetKey,
        IReadOnlyList<ElectricalComponent> components)
    {
        return presetKey switch
        {
            "PRESET_LAMP" => BuildLampSchematic(components),
            "PRESET_DOL" => BuildDolSchematic(components),
            "PRESET_STAR_DELTA" => BuildStarDeltaSchematic(components),
            "PRESET_2WIRE_AC_RELAY" => BuildTwoWireSensorRelaySchematic(components),
            _ => (new List<SchematicSymbol>(), new List<SchematicWire>())
        };
    }

    // =========================================================================
    // 1. MẠCH ĐÈN CHIẾU SÁNG DÂN DỤNG (PRESET_LAMP)
    // =========================================================================
    private static (List<SchematicSymbol>, List<SchematicWire>) BuildLampSchematic(IReadOnlyList<ElectricalComponent> comps)
    {
        var syms = new List<SchematicSymbol>();
        var wires = new List<SchematicWire>();

        var src = comps.OfType<Ac1PhaseSourceComponent>().First();
        var qf1 = comps.OfType<Mcb1PhaseComponent>().First();
        var s1 = comps.OfType<SwitchComponent>().First();
        var el1 = comps.OfType<ResidentialLampComponent>().First();

        var railL = AddSym(syms, SchematicSymbolType.PowerRailL1, 140, 40, src, ("P", src.LineTerminal.Id));
        var railN = AddSym(syms, SchematicSymbolType.PowerRailN, 180, 40, src, ("P", src.NeutralTerminal.Id));
        railN.RotationAngle = 180; // Chân P hướng xuống nối vào QF1:3

        var symQf = AddSym(syms, SchematicSymbolType.Mcb2P, 140, 100, qf1,
            ("1", qf1.In1.Id), ("2", qf1.Out2.Id), ("3", qf1.In3.Id), ("4", qf1.Out4.Id));
        var symSw = AddSym(syms, SchematicSymbolType.Switch1Way, 140, 200, s1,
            ("1", s1.Term1.Id), ("2", s1.Term2.Id));
        var symLamp = AddSym(syms, SchematicSymbolType.Lamp, 140, 300, el1,
            ("1", el1.LineTerminal.Id), ("2", el1.NeutralTerminal.Id));

        Wire(wires, railL, "P", symQf, "1", WireColorPreset.Red_L1_DCPlus, 2.4);
        Wire(wires, railN, "P", symQf, "3", WireColorPreset.Black_N_DCMinus, 2.4);
        Wire(wires, symQf, "2", symSw, "1", WireColorPreset.Red_L1_DCPlus, 2.2);
        Wire(wires, symSw, "2", symLamp, "1", WireColorPreset.Red_L1_DCPlus, 2.2);
        Wire(wires, symLamp, "2", symQf, "4", WireColorPreset.Black_N_DCMinus, 2.2,
            new SimPoint(160, 380), new SimPoint(260, 380), new SimPoint(260, 180), new SimPoint(200, 180));

        return (syms, wires);
    }

    // =========================================================================
    // 2. MẠCH KHỞI ĐỘNG TỪ ĐƠN 3 PHA TỰ GIỮ (PRESET_DOL)
    // =========================================================================
    private static (List<SchematicSymbol>, List<SchematicWire>) BuildDolSchematic(IReadOnlyList<ElectricalComponent> comps)
    {
        var syms = new List<SchematicSymbol>();
        var wires = new List<SchematicWire>();

        var src = comps.OfType<Ac3PhaseSourceComponent>().First();
        var qf1 = comps.OfType<Mcb3PhaseComponent>().First();
        var km1 = comps.OfType<ContactorComponent>().First();
        var rn1 = comps.OfType<ThermalOverloadRelayComponent>().First();
        var motor = comps.OfType<Motor3Phase3PinComponent>().First();
        var qf2 = comps.OfType<Mcb1PhaseComponent>().First();
        var btnStop = comps.OfType<PushButtonComponent>().First(b => b.DisplayName == "STOP");
        var btnStart = comps.OfType<PushButtonComponent>().First(b => b.DisplayName == "START");
        var lampRun = comps.OfType<PilotLightComponent>().First(p => p.DisplayName.Contains("RUN"));
        var lampTrip = comps.OfType<PilotLightComponent>().First(p => p.DisplayName.Contains("TRIP"));

        // --- MẠCH ĐỘNG LỰC 3 PHA (BÊN TRÁI) ---
        var rL1 = AddSym(syms, SchematicSymbolType.PowerRailL1, 60, 40, src, ("P", src.L1Terminal.Id));
        var rL2 = AddSym(syms, SchematicSymbolType.PowerRailL2, 100, 40, src, ("P", src.L2Terminal.Id));
        var rL3 = AddSym(syms, SchematicSymbolType.PowerRailL3, 140, 40, src, ("P", src.L3Terminal.Id));
        var rPe = AddSym(syms, SchematicSymbolType.PowerRailPE, 220, 400, src, ("P", src.PeTerminal.Id));

        var sQf1 = AddSym(syms, SchematicSymbolType.Mcb3P, 60, 100, qf1,
            ("1", qf1.In1.Id), ("2", qf1.Out2.Id), ("3", qf1.In3.Id), ("4", qf1.Out4.Id), ("5", qf1.In5.Id), ("6", qf1.Out6.Id));
        var sKmPow = AddSym(syms, SchematicSymbolType.PowerContact3P, 60, 200, km1,
            ("1", km1.L1In.Id), ("2", km1.T1Out.Id), ("3", km1.L2In.Id), ("4", km1.T2Out.Id), ("5", km1.L3In.Id), ("6", km1.T3Out.Id));
        var sRnPow = AddSym(syms, SchematicSymbolType.ThermalElement3P, 60, 300, rn1,
            ("1", rn1.L1In.Id), ("2", rn1.T1Out.Id), ("3", rn1.L2In.Id), ("4", rn1.T2Out.Id), ("5", rn1.L3In.Id), ("6", rn1.T3Out.Id));
        var sMotor = AddSym(syms, SchematicSymbolType.Motor3P3Pin, 60, 420, motor,
            ("U1", motor.U1.Id), ("V1", motor.V1.Id), ("W1", motor.W1.Id), ("PE", motor.Pe.Id));

        Wire(wires, rL1, "P", sQf1, "1", WireColorPreset.Red_L1_DCPlus, 2.8);
        Wire(wires, rL2, "P", sQf1, "3", WireColorPreset.Yellow_L2, 2.8);
        Wire(wires, rL3, "P", sQf1, "5", WireColorPreset.Blue_L3, 2.8);
        Wire(wires, sQf1, "2", sKmPow, "1", WireColorPreset.Red_L1_DCPlus, 2.8);
        Wire(wires, sQf1, "4", sKmPow, "3", WireColorPreset.Yellow_L2, 2.8);
        Wire(wires, sQf1, "6", sKmPow, "5", WireColorPreset.Blue_L3, 2.8);
        Wire(wires, sKmPow, "2", sRnPow, "1", WireColorPreset.Red_L1_DCPlus, 2.8);
        Wire(wires, sKmPow, "4", sRnPow, "3", WireColorPreset.Yellow_L2, 2.8);
        Wire(wires, sKmPow, "6", sRnPow, "5", WireColorPreset.Blue_L3, 2.8);
        Wire(wires, sRnPow, "2", sMotor, "U1", WireColorPreset.Red_L1_DCPlus, 2.8);
        Wire(wires, sRnPow, "4", sMotor, "V1", WireColorPreset.Yellow_L2, 2.8);
        Wire(wires, sRnPow, "6", sMotor, "W1", WireColorPreset.Blue_L3, 2.8);
        Wire(wires, rPe, "P", sMotor, "PE", WireColorPreset.Green_PE, 2.4, new SimPoint(240, 460));

        // --- MẠCH ĐIỀU KHIỂN 220VAC (BÊN PHẢI) ---
        var cL1 = AddSym(syms, SchematicSymbolType.PowerRailL1, 360, 40, src, ("P", src.L1Terminal.Id));
        var sQf2 = AddSym(syms, SchematicSymbolType.Mcb1P, 360, 100, qf2, ("1", qf2.In1.Id), ("2", qf2.Out2.Id));
        var jAfterQf2 = AddJunction(syms, 370, 170);

        var sRnNc = AddSym(syms, SchematicSymbolType.ThermalContactNC, 360, 200, rn1, ("1", rn1.Nc95.Id), ("2", rn1.Nc96.Id));
        var sStop = AddSym(syms, SchematicSymbolType.PushButtonNC, 360, 280, btnStop, ("1", btnStop.TopTerminal.Id), ("2", btnStop.BottomTerminal.Id));
        var jAfterStop = AddJunction(syms, 370, 350);

        var sStart = AddSym(syms, SchematicSymbolType.PushButtonNO, 360, 380, btnStart, ("1", btnStart.TopTerminal.Id), ("2", btnStart.BottomTerminal.Id));
        var sKmAux = AddSym(syms, SchematicSymbolType.AuxContactNO, 460, 380, km1, ("1", km1.No13!.Id), ("2", km1.No14!.Id));
        var jBeforeCoil = AddJunction(syms, 370, 450);

        var sKmCoil = AddSym(syms, SchematicSymbolType.ContactorCoil, 360, 480, km1, ("1", km1.CoilA1.Id), ("2", km1.CoilA2.Id));
        var sLampRun = AddSym(syms, SchematicSymbolType.PilotLight, 560, 480, lampRun, ("1", lampRun.X1.Id), ("2", lampRun.X2.Id));

        var sRnNo = AddSym(syms, SchematicSymbolType.ThermalContactNO, 660, 280, rn1, ("1", rn1.No97.Id), ("2", rn1.No98.Id));
        var sLampTrip = AddSym(syms, SchematicSymbolType.PilotLight, 660, 480, lampTrip, ("1", lampTrip.X1.Id), ("2", lampTrip.X2.Id));

        var jNeutral1 = AddJunction(syms, 370, 550);
        var jNeutral2 = AddJunction(syms, 570, 550);
        var cN = AddSym(syms, SchematicSymbolType.PowerRailN, 360, 580, src, ("P", src.NeutralTerminal.Id));

        Wire(wires, cL1, "P", sQf2, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sQf2, "2", jAfterQf2, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jAfterQf2, "J", sRnNc, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sRnNc, "2", sStop, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sStop, "2", jAfterStop, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jAfterStop, "J", sStart, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jAfterStop, "J", sKmAux, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(480, 360));
        Wire(wires, sStart, "2", jBeforeCoil, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sKmAux, "2", jBeforeCoil, "J", WireColorPreset.Red_L1_DCPlus, new SimPoint(480, 460));
        Wire(wires, jBeforeCoil, "J", sKmCoil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jBeforeCoil, "J", sLampRun, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(580, 460));

        // Nhánh báo quá tải RN 97-98 -> H2 (TRIP)
        Wire(wires, jAfterQf2, "J", sRnNo, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(680, 180));
        Wire(wires, sRnNo, "2", sLampTrip, "1", WireColorPreset.Red_L1_DCPlus);

        // Thanh trung tính N nối chung A2, H1:X2, H2:X2
        Wire(wires, sKmCoil, "2", jNeutral1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jNeutral1, "J", cN, "P", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sLampRun, "2", jNeutral2, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jNeutral2, "J", jNeutral1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sLampTrip, "2", jNeutral2, "J", WireColorPreset.Black_N_DCMinus, new SimPoint(680, 560));

        return (syms, wires);
    }

    // =========================================================================
    // 3. MẠCH KHỞI ĐỘNG SAO – TAM GIÁC (PRESET_STAR_DELTA)
    // =========================================================================
    private static (List<SchematicSymbol>, List<SchematicWire>) BuildStarDeltaSchematic(IReadOnlyList<ElectricalComponent> comps)
    {
        var syms = new List<SchematicSymbol>();
        var wires = new List<SchematicWire>();

        var src = comps.OfType<Ac3PhaseSourceComponent>().First();
        var qf1 = comps.OfType<Mcb3PhaseComponent>().First();
        var km = comps.OfType<ContactorComponent>().First(c => c.DisplayName == "KM");
        var kd = comps.OfType<ContactorComponent>().First(c => c.DisplayName.StartsWith("KD"));
        var ky = comps.OfType<ContactorComponent>().First(c => c.DisplayName.StartsWith("KY"));
        var motor = comps.OfType<Motor3Phase6PinComponent>().First();
        var qf2 = comps.OfType<Mcb1PhaseComponent>().First();
        var btnStop = comps.OfType<PushButtonComponent>().First(b => b.DisplayName == "STOP");
        var btnStart = comps.OfType<PushButtonComponent>().First(b => b.DisplayName == "START");
        var timer = comps.OfType<TimerOnDelayComponent>().First();
        var lampStar = comps.OfType<PilotLightComponent>().First(p => p.DisplayName.Contains("Y"));
        var lampDelta = comps.OfType<PilotLightComponent>().First(p => p.DisplayName.Contains("Δ"));

        // --- MẠCH ĐỘNG LỰC 3 PHA SAO - TAM GIÁC (BÊN TRÁI) ---
        var rL1 = AddSym(syms, SchematicSymbolType.PowerRailL1, 40, 40, src, ("P", src.L1Terminal.Id));
        var rL2 = AddSym(syms, SchematicSymbolType.PowerRailL2, 80, 40, src, ("P", src.L2Terminal.Id));
        var rL3 = AddSym(syms, SchematicSymbolType.PowerRailL3, 120, 40, src, ("P", src.L3Terminal.Id));
        var rPe = AddSym(syms, SchematicSymbolType.PowerRailPE, 160, 340, src, ("P", src.PeTerminal.Id));

        var sQf1 = AddSym(syms, SchematicSymbolType.Mcb3P, 40, 100, qf1,
            ("1", qf1.In1.Id), ("2", qf1.Out2.Id), ("3", qf1.In3.Id), ("4", qf1.Out4.Id), ("5", qf1.In5.Id), ("6", qf1.Out6.Id));

        var jBusL1 = AddJunction(syms, 50, 190);
        var jBusL2 = AddJunction(syms, 90, 210);
        var jBusL3 = AddJunction(syms, 130, 230);

        var sKmPow = AddSym(syms, SchematicSymbolType.PowerContact3P, 40, 260, km,
            ("1", km.L1In.Id), ("2", km.T1Out.Id), ("3", km.L2In.Id), ("4", km.T2Out.Id), ("5", km.L3In.Id), ("6", km.T3Out.Id));
        var sKdPow = AddSym(syms, SchematicSymbolType.PowerContact3P, 200, 260, kd,
            ("1", kd.L1In.Id), ("2", kd.T1Out.Id), ("3", kd.L2In.Id), ("4", kd.T2Out.Id), ("5", kd.L3In.Id), ("6", kd.T3Out.Id));
        var sKyPow = AddSym(syms, SchematicSymbolType.PowerContact3P, 360, 260, ky,
            ("1", ky.L1In.Id), ("2", ky.T1Out.Id), ("3", ky.L2In.Id), ("4", ky.T2Out.Id), ("5", ky.L3In.Id), ("6", ky.T3Out.Id));

        var sMotor = AddSym(syms, SchematicSymbolType.Motor3P6Pin, 40, 360, motor,
            ("U1", motor.U1.Id), ("V1", motor.V1.Id), ("W1", motor.W1.Id),
            ("U2", motor.U2.Id), ("V2", motor.V2.Id), ("W2", motor.W2.Id), ("PE", motor.Pe.Id));

        // 3 nút chung U2 / V2 / W2 phía dưới để nối gọn từ KD & KY vào 3 đầu cuối động cơ
        var jU2 = AddJunction(syms, 250, 470);
        var jV2 = AddJunction(syms, 290, 490);
        var jW2 = AddJunction(syms, 210, 510);

        // Nguồn -> QF1 -> Thanh chia pha -> KM & KD
        Wire(wires, rL1, "P", sQf1, "1", WireColorPreset.Red_L1_DCPlus, 2.6);
        Wire(wires, rL2, "P", sQf1, "3", WireColorPreset.Yellow_L2, 2.6);
        Wire(wires, rL3, "P", sQf1, "5", WireColorPreset.Blue_L3, 2.6);

        Wire(wires, sQf1, "2", jBusL1, "J", WireColorPreset.Red_L1_DCPlus, 2.6);
        Wire(wires, sQf1, "4", jBusL2, "J", WireColorPreset.Yellow_L2, 2.6);
        Wire(wires, sQf1, "6", jBusL3, "J", WireColorPreset.Blue_L3, 2.6);

        Wire(wires, jBusL1, "J", sKmPow, "1", WireColorPreset.Red_L1_DCPlus, 2.6);
        Wire(wires, jBusL2, "J", sKmPow, "3", WireColorPreset.Yellow_L2, 2.6);
        Wire(wires, jBusL3, "J", sKmPow, "5", WireColorPreset.Blue_L3, 2.6);

        Wire(wires, jBusL1, "J", sKdPow, "1", WireColorPreset.Red_L1_DCPlus, 2.6, new SimPoint(220, 200));
        Wire(wires, jBusL2, "J", sKdPow, "3", WireColorPreset.Yellow_L2, 2.6, new SimPoint(260, 220));
        Wire(wires, jBusL3, "J", sKdPow, "5", WireColorPreset.Blue_L3, 2.6, new SimPoint(300, 240));

        // KM -> U1, V1, W1 + PE
        Wire(wires, sKmPow, "2", sMotor, "U1", WireColorPreset.Red_L1_DCPlus, 2.6);
        Wire(wires, sKmPow, "4", sMotor, "V1", WireColorPreset.Yellow_L2, 2.6);
        Wire(wires, sKmPow, "6", sMotor, "W1", WireColorPreset.Blue_L3, 2.6);
        Wire(wires, rPe, "P", sMotor, "PE", WireColorPreset.Green_PE, 2.2, new SimPoint(180, 400));

        // Cầu chụm sao trên đỉnh KY: L1 - L2 - L3
        Wire(wires, sKyPow, "1", sKyPow, "3", WireColorPreset.Black_N_DCMinus, 2.6, new SimPoint(380, 240), new SimPoint(420, 240));
        Wire(wires, sKyPow, "3", sKyPow, "5", WireColorPreset.Black_N_DCMinus, 2.6, new SimPoint(420, 240), new SimPoint(460, 240));

        // Đầu ra KD (T1->W2, T2->U2, T3->V2) & KY (T1->U2, T2->V2, T3->W2) -> Động cơ U2, V2, W2
        Wire(wires, sKdPow, "2", jW2, "J", WireColorPreset.Red_L1_DCPlus, 2.4);
        Wire(wires, sKdPow, "4", jU2, "J", WireColorPreset.Yellow_L2, 2.4);
        Wire(wires, sKdPow, "6", jV2, "J", WireColorPreset.Blue_L3, 2.4);

        Wire(wires, sKyPow, "2", jU2, "J", WireColorPreset.Yellow_L2, 2.4, new SimPoint(380, 480));
        Wire(wires, sKyPow, "4", jV2, "J", WireColorPreset.Blue_L3, 2.4, new SimPoint(420, 500));
        Wire(wires, sKyPow, "6", jW2, "J", WireColorPreset.Red_L1_DCPlus, 2.4, new SimPoint(460, 520));

        Wire(wires, jU2, "J", sMotor, "U2", WireColorPreset.Yellow_L2, 2.4, new SimPoint(60, 480));
        Wire(wires, jV2, "J", sMotor, "V2", WireColorPreset.Blue_L3, 2.4, new SimPoint(100, 500));
        Wire(wires, jW2, "J", sMotor, "W2", WireColorPreset.Red_L1_DCPlus, 2.4, new SimPoint(140, 520));

        // --- MẠCH ĐIỀU KHIỂN SAO - TAM GIÁC (BÊN PHẢI) ---
        var cL1 = AddSym(syms, SchematicSymbolType.PowerRailL1, 560, 40, src, ("P", src.L1Terminal.Id));
        var sQf2 = AddSym(syms, SchematicSymbolType.Mcb1P, 560, 100, qf2, ("1", qf2.In1.Id), ("2", qf2.Out2.Id));
        var sStop = AddSym(syms, SchematicSymbolType.PushButtonNC, 560, 180, btnStop, ("1", btnStop.TopTerminal.Id), ("2", btnStop.BottomTerminal.Id));
        var jStop = AddJunction(syms, 570, 250);

        var sStart = AddSym(syms, SchematicSymbolType.PushButtonNO, 560, 280, btnStart, ("1", btnStart.TopTerminal.Id), ("2", btnStart.BottomTerminal.Id));
        var sKmAux = AddSym(syms, SchematicSymbolType.AuxContactNO, 640, 280, km, ("1", km.No13!.Id), ("2", km.No14!.Id));

        // Thanh ngang điều khiển sau nút START (cấp chung KM:A1, KT:A1, KT:15)
        var jRun1 = AddJunction(syms, 570, 350);
        var jRun2 = AddJunction(syms, 670, 350);
        var jRun3 = AddJunction(syms, 770, 350);

        var sKmCoil = AddSym(syms, SchematicSymbolType.ContactorCoil, 560, 480, km, ("1", km.CoilA1.Id), ("2", km.CoilA2.Id));
        var sKtCoil = AddSym(syms, SchematicSymbolType.TimerCoilOnDelay, 660, 480, timer, ("1", timer.CoilA1.Id), ("2", timer.CoilA2.Id));

        // Nhánh Sao (Y): KT(15-16 NC) -> KD(21-22 NC khóa chéo) -> KY Coil || H_Y
        var sKtNc = AddSym(syms, SchematicSymbolType.TimerContactOnDelayNC, 760, 380, timer, ("1", timer.TimedCom.Id), ("2", timer.TimedNcOrStar.Id));
        var sKdNc = AddSym(syms, SchematicSymbolType.AuxContactNC, 760, 460, kd, ("1", kd.Nc21!.Id), ("2", kd.Nc22!.Id));
        var jKyTop = AddJunction(syms, 770, 530);
        var sKyCoil = AddSym(syms, SchematicSymbolType.ContactorCoil, 760, 560, ky, ("1", ky.CoilA1.Id), ("2", ky.CoilA2.Id));
        var sLampY = AddSym(syms, SchematicSymbolType.PilotLight, 840, 560, lampStar, ("1", lampStar.X1.Id), ("2", lampStar.X2.Id));

        // Nhánh Tam giác (Δ): KT(15-18 NO) -> KY(21-22 NC khóa chéo) -> KD Coil || H_Δ
        var sKtNo = AddSym(syms, SchematicSymbolType.TimerContactOnDelayNO, 940, 380, timer, ("1", timer.TimedCom.Id), ("2", timer.TimedNoOrDelta.Id));
        var sKyNc = AddSym(syms, SchematicSymbolType.AuxContactNC, 940, 460, ky, ("1", ky.Nc21!.Id), ("2", ky.Nc22!.Id));
        var jKdTop = AddJunction(syms, 950, 530);
        var sKdCoil = AddSym(syms, SchematicSymbolType.ContactorCoil, 940, 560, kd, ("1", kd.CoilA1.Id), ("2", kd.CoilA2.Id));
        var sLampD = AddSym(syms, SchematicSymbolType.PilotLight, 1020, 560, lampDelta, ("1", lampDelta.X1.Id), ("2", lampDelta.X2.Id));

        // Thanh N chung đáy mạch điều khiển
        var jN1 = AddJunction(syms, 570, 630);
        var jN2 = AddJunction(syms, 670, 630);
        var jN3 = AddJunction(syms, 770, 630);
        var jN4 = AddJunction(syms, 850, 630);
        var jN5 = AddJunction(syms, 950, 630);
        var cN = AddSym(syms, SchematicSymbolType.PowerRailN, 560, 660, src, ("P", src.NeutralTerminal.Id));

        Wire(wires, cL1, "P", sQf2, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sQf2, "2", sStop, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sStop, "2", jStop, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jStop, "J", sStart, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jStop, "J", sKmAux, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(660, 260));
        Wire(wires, sStart, "2", jRun1, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sKmAux, "2", jRun1, "J", WireColorPreset.Red_L1_DCPlus, new SimPoint(660, 360));

        Wire(wires, jRun1, "J", sKmCoil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jRun1, "J", jRun2, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jRun2, "J", sKtCoil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jRun2, "J", jRun3, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jRun3, "J", sKtNc, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jRun3, "J", sKtNo, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(960, 360));

        Wire(wires, sKtNc, "2", sKdNc, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sKdNc, "2", jKyTop, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jKyTop, "J", sKyCoil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jKyTop, "J", sLampY, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(860, 540));

        Wire(wires, sKtNo, "2", sKyNc, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, sKyNc, "2", jKdTop, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jKdTop, "J", sKdCoil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jKdTop, "J", sLampD, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(1040, 540));

        // Đấu trung tính N
        Wire(wires, sKmCoil, "2", jN1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN1, "J", cN, "P", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sKtCoil, "2", jN2, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN2, "J", jN1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sKyCoil, "2", jN3, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN3, "J", jN2, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sLampY, "2", jN4, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN4, "J", jN3, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sKdCoil, "2", jN5, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN5, "J", jN4, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sLampD, "2", jN5, "J", WireColorPreset.Black_N_DCMinus, new SimPoint(1040, 640));

        return (syms, wires);
    }

    // =========================================================================
    // 4. MẠCH CẢM BIẾN 2 DÂY AC KÍCH RƠ-LE (PRESET_2WIRE_AC_RELAY)
    // =========================================================================
    private static (List<SchematicSymbol>, List<SchematicWire>) BuildTwoWireSensorRelaySchematic(IReadOnlyList<ElectricalComponent> comps)
    {
        var syms = new List<SchematicSymbol>();
        var wires = new List<SchematicWire>();

        var src = comps.OfType<Ac1PhaseSourceComponent>().First();
        var qf1 = comps.OfType<Mcb1PhaseComponent>().First();
        var sensor = comps.OfType<IndustrialSensorComponent>().First();
        var relay = comps.OfType<IntermediateRelayComponent>().First();
        var vm = comps.OfType<VoltmeterComponent>().First();
        var lamp = comps.OfType<PilotLightComponent>().First();
        var pole1 = relay.Poles[0];

        var rL = AddSym(syms, SchematicSymbolType.PowerRailL1, 100, 40, src, ("P", src.LineTerminal.Id));
        var rN = AddSym(syms, SchematicSymbolType.PowerRailN, 140, 40, src, ("P", src.NeutralTerminal.Id));
        rN.RotationAngle = 180;

        var sQf1 = AddSym(syms, SchematicSymbolType.Mcb2P, 100, 100, qf1,
            ("1", qf1.In1.Id), ("2", qf1.Out2.Id), ("3", qf1.In3.Id), ("4", qf1.Out4.Id));

        var jLine = AddJunction(syms, 250, 170);
        var sSens = AddSym(syms, SchematicSymbolType.SensorContactNO, 240, 200, sensor, ("1", sensor.BnPlus.Id), ("2", sensor.BuMinus.Id));
        var jCoilTop = AddJunction(syms, 250, 270);
        var sK1Coil = AddSym(syms, SchematicSymbolType.ContactorCoil, 240, 300, relay, ("1", relay.CoilA1.Id), ("2", relay.CoilA2.Id));
        var sVm = AddSym(syms, SchematicSymbolType.Voltmeter, 340, 300, vm, ("1", vm.V1.Id), ("2", vm.V2.Id));

        var sK1No = AddSym(syms, SchematicSymbolType.AuxContactNO, 460, 200, relay, ("1", pole1.Com.Id), ("2", pole1.No.Id));
        var sLamp = AddSym(syms, SchematicSymbolType.PilotLight, 460, 300, lamp, ("1", lamp.X1.Id), ("2", lamp.X2.Id));

        var jN1 = AddJunction(syms, 250, 390);
        var jN2 = AddJunction(syms, 350, 390);

        Wire(wires, rL, "P", sQf1, "1", WireColorPreset.Red_L1_DCPlus, 2.4);
        Wire(wires, rN, "P", sQf1, "3", WireColorPreset.Black_N_DCMinus, 2.4);

        Wire(wires, sQf1, "2", jLine, "J", WireColorPreset.Red_L1_DCPlus, 2.2, new SimPoint(120, 180));
        Wire(wires, jLine, "J", sSens, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jLine, "J", sK1No, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(480, 180));

        Wire(wires, sSens, "2", jCoilTop, "J", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jCoilTop, "J", sK1Coil, "1", WireColorPreset.Red_L1_DCPlus);
        Wire(wires, jCoilTop, "J", sVm, "1", WireColorPreset.Red_L1_DCPlus, new SimPoint(360, 280));

        Wire(wires, sK1No, "2", sLamp, "1", WireColorPreset.Red_L1_DCPlus);

        Wire(wires, sK1Coil, "2", jN1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sVm, "2", jN2, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, jN2, "J", jN1, "J", WireColorPreset.Black_N_DCMinus);
        Wire(wires, sLamp, "2", jN2, "J", WireColorPreset.Black_N_DCMinus, new SimPoint(480, 400));
        Wire(wires, jN1, "J", sQf1, "4", WireColorPreset.Black_N_DCMinus, new SimPoint(160, 400));

        return (syms, wires);
    }

    private static SchematicSymbol AddSym(
        List<SchematicSymbol> list,
        SchematicSymbolType type,
        double x, double y,
        ElectricalComponent comp,
        params (string PinId, string TermId)[] pinMaps)
    {
        var sym = SchematicSymbolFactory.Create(type, x, y);
        sym.LinkedComponentId = comp.Id;
        foreach (var (pid, tid) in pinMaps)
        {
            var pin = sym.GetPin(pid);
            if (pin is not null)
                pin.LinkedTerminalId = tid;
        }
        list.Add(sym);
        return sym;
    }

    private static SchematicSymbol AddJunction(List<SchematicSymbol> list, double x, double y)
    {
        var j = SchematicSymbolFactory.Create(SchematicSymbolType.JunctionDot, x, y);
        list.Add(j);
        return j;
    }

    private static void Wire(
        List<SchematicWire> list,
        SchematicSymbol symA, string pinAId,
        SchematicSymbol symB, string pinBId,
        WireColorPreset color,
        params SimPoint[] waypoints) =>
        Wire(list, symA, pinAId, symB, pinBId, color, 2.0, waypoints);

    private static void Wire(
        List<SchematicWire> list,
        SchematicSymbol symA, string pinAId,
        SchematicSymbol symB, string pinBId,
        WireColorPreset color,
        double width,
        params SimPoint[] waypoints)
    {
        var pA = symA.GetPin(pinAId) ?? throw new InvalidOperationException($"Pin '{pinAId}' not found on {symA.SymbolType}");
        var pB = symB.GetPin(pinBId) ?? throw new InvalidOperationException($"Pin '{pinBId}' not found on {symB.SymbolType}");
        list.Add(new SchematicWire(pA, pB, color, waypoints.Length > 0 ? waypoints : null, width));
    }
}
