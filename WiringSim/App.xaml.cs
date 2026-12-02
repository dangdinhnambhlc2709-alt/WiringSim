using System.IO;
using System.Windows;
using System.Windows.Media;
using WiringSim.Models;
using WiringSim.Models.Components.Control;
using WiringSim.Models.Components.Loads;
using WiringSim.Models.Components.Sources;
using WiringSim.Models.Enums;
using WiringSim.Models.Plc;
using WiringSim.Models.Presets;
using WiringSim.Models.Schematic;
using WiringSim.Models.Serialization;
using WiringSim.Simulation;
using WiringSim.UI;
using WiringSim.UI.Controls;
using WiringSim.UI.Helpers;
using WiringSim.UI.Services;

namespace WiringSim;

public partial class App : Application
{
    private void OnStartup(object sender, StartupEventArgs e)
    {
        LocalizationManager.Initialize();

        if (e.Args.Any(a => string.Equals(a, "--verify", StringComparison.OrdinalIgnoreCase)))
        {
            int code = RunSelfVerification();
            Shutdown(code);
            return;
        }

        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    private static int RunSelfVerification()
    {
        try
        {
            var engine = new CircuitSimulationEngine(new WpfSimulationTimer());

            // 1. Kiểm tra đồng bộ 100% key giữa Strings.vi.json và Strings.en.json trong WiringSim.Core + adapter WPF + ContextMenu
            var viDict = WiringSim.Core.Services.LocalizationManager.GetDictionary("vi");
            var enDict = WiringSim.Core.Services.LocalizationManager.GetDictionary("en");
            Assert(viDict.Count > 0 && enDict.Count > 0, "Suite 1: Bộ từ điển JSON nhúng trong WiringSim.Core không được rỗng!");
            foreach (string key in viDict.Keys)
                Assert(enDict.ContainsKey(key), $"Suite 1: Thiếu key '{key}' trong Strings.en.json!");
            foreach (string key in enDict.Keys)
                Assert(viDict.ContainsKey(key), $"Suite 1: Thiếu key '{key}' trong Strings.vi.json!");

            foreach (string lang in new[] { "vi", "en" })
            {
                LocalizationManager.SetLanguage(lang);
                Assert(Application.Current?.TryFindResource("Str.App.Title") is string appTitle && !string.IsNullOrWhiteSpace(appTitle),
                    $"Suite 1 ({lang}): WPF ResourceDictionary adapter phải đồng bộ được Str.App.Title!");
                foreach (var desc in ComponentRegistry.Items)
                {
                    Assert(!desc.Title.StartsWith('[') && !desc.Subtitle.StartsWith('['),
                        $"Suite 1 ({lang}): Thiếu chuỗi bản địa hóa cho {desc.TypeKey}.");
                    var sample = desc.Factory();
                    var ctx = ContextMenuBuilder.BuildComponentMenu(sample, AppMode.Design, null, _ => { }, () => { });
                    Assert(ctx.Items.Count >= 4, $"Suite 1 ({lang}): ContextMenu cho {desc.TypeKey} thiếu mục.");
                }
            }

            // 2. Kiểm tra Metadata phiên bản v1.4.1_Release, nhận diện MSIX, LocalAppData & bộ lọc UpdateService Windows/Android
            string infoVer = UpdateService.GetCurrentInformationalVersion();
            Assert(string.Equals(infoVer, "v1.4.1_Release", StringComparison.Ordinal),
                $"Suite 2: InformationalVersion phải là 'v1.4.1_Release' (thực tế: '{infoVer}').");
            Assert(UpdateService.NormalizeVersion("v1.4.1_Release") == new Version(1, 4, 1),
                "Suite 2: NormalizeVersion('v1.4.1_Release') phải trả về 1.4.1.");
            Assert(!UpdateService.IsRunningAsUwpOrMsix(),
                "Suite 2: Khi chạy bản unpackaged --verify, IsRunningAsUwpOrMsix() phải trả về false.");
            Assert(string.Equals(UpdateService.StoreProductUrl, "ms-windows-store://pdp/?productid=9N57PSG4H02L", StringComparison.Ordinal),
                "Suite 2: StoreProductUrl phải trỏ đúng tới 9N57PSG4H02L.");
            string expectedLocalAppDataRoot = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WiringSim");
            Assert(AppSettingsStore.SettingsPath.StartsWith(expectedLocalAppDataRoot, StringComparison.OrdinalIgnoreCase),
                $"Suite 2: AppSettingsStore.SettingsPath phải nằm trong %LocalAppData%\\WiringSim (thực tế: '{AppSettingsStore.SettingsPath}').");
            Assert(UpdateService.IsVersionSkipped("v1.4.1_Release", "v1.4.1"),
                "Suite 2: IsVersionSkipped phải nhận diện trùng phiên bản đã bỏ qua.");
            var mockRelease = new UpdateCheckResult(
                UpdateCheckStatus.UpdateAvailable,
                infoVer,
                LatestTagName: "v1.4.1_Release",
                SetupAssetUrl: "https://example.com/WiringSim_Setup_v1.4.1.exe",
                SetupAssetFileName: "WiringSim_Setup_v1.4.1.exe",
                PortableZipUrl: "https://example.com/WiringSim_v1.4.1_Release_win-x64.zip",
                PortableZipFileName: "WiringSim_v1.4.1_Release_win-x64.zip");
            var preferred = UpdateService.SelectPreferredAsset(mockRelease);
            Assert(!string.IsNullOrWhiteSpace(preferred.Url) && !string.IsNullOrWhiteSpace(preferred.FileName),
                "Suite 2: SelectPreferredAsset phải chọn được gói cập nhật phù hợp (Setup/Portable).");

            // Kiểm tra bộ lọc tách bạch Windows vs Android trên cùng danh sách GitHub Releases
            const string mixedReleasesJson = """
            [
              { "tag_name": "android-v2.0.0", "draft": false, "prerelease": false, "html_url": "https://example.com/android-2.0.0", "body": "Android release", "assets": [ { "name": "WiringSim-v2.0.0.apk", "browser_download_url": "https://example.com/WiringSim-v2.0.0.apk" } ] },
              { "tag_name": "v1.9.0_Beta", "draft": false, "prerelease": true, "html_url": "https://example.com/beta", "body": "Prerelease", "assets": [ { "name": "WiringSim_Setup_v1.9.0.exe", "browser_download_url": "https://example.com/setup-1.9.0.exe" } ] },
              { "tag_name": "v1.4.1_Release", "draft": false, "prerelease": false, "html_url": "https://example.com/win-1.4.1", "body": "Windows 1.4.1", "assets": [ { "name": "WiringSim_Setup_v1.4.1.exe", "browser_download_url": "https://example.com/WiringSim_Setup_v1.4.1.exe" } ] }
            ]
            """;
            var winFilterRes = UpdateService.EvaluateWindowsReleasesJson(mixedReleasesJson, "v1.4.1_Release");
            Assert(winFilterRes.Status == UpdateCheckStatus.UpToDate && winFilterRes.LatestTagName == "v1.4.1_Release",
                $"Suite 2: Windows updater phải bỏ qua android-v2.0.0 và prerelease (thực tế: {winFilterRes.Status} / {winFilterRes.LatestTagName}).");
            var androidFilterRes = WiringSim.Core.Services.GitHubUpdateService.EvaluateAndroidReleasesJson(mixedReleasesJson, "v1.4.0");
            Assert(androidFilterRes.Status == WiringSim.Core.Services.AppUpdateStatus.UpdateAvailable
                   && androidFilterRes.LatestTagName == "android-v2.0.0"
                   && androidFilterRes.HasDirectApkAsset,
                $"Suite 2: Android updater phải chọn android-v2.0.0 kèm .apk (thực tế: {androidFilterRes.Status} / {androidFilterRes.LatestTagName}).");

            // 3. Kiểm tra CKC AH3-3 Interactive Rotary Timer (8 chân: 2-7 PWR, 1-3-4 tức thời, 8-5-6 định thời + xoay góc)
            LocalizationManager.SetLanguage("vi");
            var ac1 = new Ac1PhaseSourceComponent();
            var ah3 = new RotaryTimerAh3Component { CoilRating = CoilVoltageRating.AC_220V };
            ah3.SetDelayFromDialAngle(0.0); // 12 giờ trên thang 0-10s = 5.0s!
            Assert(Math.Abs(ah3.DelaySeconds - 5.0) < 0.3, $"Suite 3: Kim AH3-3 góc 0° phải là ~5s (thực tế: {ah3.DelaySeconds}s).");
            ah3.SetDelaySeconds(1.0);
            var hInst = new PilotLightComponent(PilotLightColor.Green);
            var hTimed = new PilotLightComponent(PilotLightColor.Red);
            var ah3Wires = new List<WireModel>
            {
                new(ac1.LineTerminal, ah3.Power2, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, ah3.Power7, WireColorPreset.Black_N_DCMinus),
                new(ac1.LineTerminal, ah3.InstCom1, WireColorPreset.Red_L1_DCPlus),
                new(ah3.InstNo3, hInst.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hInst.X2, WireColorPreset.Black_N_DCMinus),
                new(ac1.LineTerminal, ah3.TimedCom8, WireColorPreset.Red_L1_DCPlus),
                new(ah3.TimedNo6, hTimed.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hTimed.X2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([ac1, ah3, hInst, hTimed], ah3Wires);
            engine.Start();
            engine.StepSimulation(0.1);
            Assert(ah3.IsCoilEnergized && hInst.IsLit && !ah3.IsTimeUp && !hTimed.IsLit,
                "Suite 3: AH3-3 khi mới cấp nguồn phải bật ON, đóng 1-3 tức thời và CHƯA đóng 8-6.");
            for (int i = 0; i < 25; i++) engine.StepSimulation(0.05);
            Assert(ah3.IsTimeUp && hTimed.IsLit,
                "Suite 3: AH3-3 sau khi hết thời gian trễ phải bật LED UP và đóng 8-6 làm sáng đèn định thời!");
            engine.Stop();

            // 4. Kiểm tra Nút nhấn LA38 (kép NC 11-12 + NO 23-24), Nút nhấn có đèn 6 chân & E-Stop (nhấn khóa / xoay nhả)
            var pbLa38 = new PushButtonComponent(isNormallyClosed: false);
            Assert(pbLa38.ContactConfig == PushButtonContactConfig.Dual1NO1NC && pbLa38.Terminals.Count == 4 &&
                   pbLa38.NcIn1?.Id == "11" && pbLa38.NcOut2?.Id == "12" && pbLa38.NoIn3?.Id == "23" && pbLa38.NoOut4?.Id == "24",
                "Suite 4: Nút nhấn LA38 mặc định phải có đủ 4 chân 11-12(NC) và 23-24(NO)!");

            var illumPb = new IlluminatedPushButtonComponent { VoltageRating = CoilVoltageRating.AC_220V };
            var estop = new EmergencyStopComponent();
            var hEstopNc = new PilotLightComponent(PilotLightColor.Green);
            var hEstopNo = new PilotLightComponent(PilotLightColor.Red);
            var pbWires = new List<WireModel>
            {
                new(ac1.LineTerminal, illumPb.LampX1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, illumPb.LampX2, WireColorPreset.Black_N_DCMinus),
                new(ac1.LineTerminal, estop.Nc11, WireColorPreset.Red_L1_DCPlus),
                new(estop.Nc12, hEstopNc.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hEstopNc.X2, WireColorPreset.Black_N_DCMinus),
                new(ac1.LineTerminal, estop.SecondTop!, WireColorPreset.Red_L1_DCPlus),
                new(estop.SecondBot!, hEstopNo.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hEstopNo.X2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([ac1, illumPb, estop, hEstopNc, hEstopNo], pbWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(illumPb.IsLit && hEstopNc.IsLit && !hEstopNo.IsLit,
                "Suite 4: Đèn nút nhấn 6 chân phải sáng; E-Stop nhả phải đóng 11-12 và mở 23-24.");
            estop.ToggleEngage();
            engine.StepSimulation(0.05);
            Assert(estop.IsEngaged && !hEstopNc.IsLit && hEstopNo.IsLit,
                "Suite 4: E-Stop khi nhấn khóa phải mở 11-12 và đóng 23-24!");
            engine.Stop();

            // 5. Kiểm tra Cầu chì (đứt khi quá tải & đứt khi ngắn mạch) + Cầu dao đảo chiều + Chuyển mạch Volt KDE 7 vị trí
            var src3 = new Ac3PhaseSourceComponent();
            var fuse4A = new FuseComponent { RatedAmps = 4 };
            var motor75 = new Motor3Phase3PinComponent { RatedPowerKw = 7.5 }; // 15.5A > 4A!
            var fuseWires = new List<WireModel>
            {
                new(src3.L1Terminal, fuse4A.In1, WireColorPreset.Red_L1_DCPlus),
                new(fuse4A.Out2, motor75.U1, WireColorPreset.Red_L1_DCPlus),
                new(src3.L2Terminal, motor75.V1, WireColorPreset.Yellow_L2),
                new(src3.L3Terminal, motor75.W1, WireColorPreset.Blue_L3)
            };
            engine.BindCircuit([src3, fuse4A, motor75], fuseWires);
            engine.Start();
            for (int i = 0; i < 6; i++) engine.StepSimulation(0.05);
            Assert(fuse4A.IsBlown, $"Suite 5A: Cầu chì 4A cấp cho động cơ 7.5kW (15.5A) phải tự động ĐỨT CHÌ! (I={fuse4A.MeasuredCurrentAmps}A)");
            fuse4A.ResetFuse();
            Assert(!fuse4A.IsBlown, "Suite 5A: Thay cầu chì mới phải khôi phục trạng thái nguyên vẹn.");
            engine.Stop();

            // Chuyển mạch KDE 7 vị trí nối đồng hồ Volt 500V
            var camVolt = new CamSwitchComponent();
            var vm = new VoltmeterComponent { MeasureKind = CurrentKind.AC, Range = VoltmeterRange.Range_500V };
            var camWires = new List<WireModel>
            {
                new(src3.L1Terminal, camVolt.InR, WireColorPreset.Red_L1_DCPlus),
                new(src3.L2Terminal, camVolt.InS, WireColorPreset.Yellow_L2),
                new(src3.L3Terminal, camVolt.InT, WireColorPreset.Blue_L3),
                new(src3.NeutralTerminal, camVolt.InNOrCom!, WireColorPreset.Black_N_DCMinus),
                new(camVolt.Out1, vm.V1, WireColorPreset.Red_L1_DCPlus),
                new(camVolt.Out2, vm.V2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([src3, camVolt, vm], camWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(vm.MeasuredVoltage < 1.0, "Suite 5B: KDE ở nấc 0 phải đo 0V.");
            camVolt.PositionIndex = 1; // RS -> 380V
            engine.StepSimulation(0.05);
            Assert(Math.Abs(vm.MeasuredVoltage - 380.0) <= 3.0, $"Suite 5B: KDE ở nấc RS phải đo ~380V (thực tế: {vm.MeasuredVoltage}V).");
            camVolt.PositionIndex = 4; // RN -> 220V
            engine.StepSimulation(0.05);
            Assert(Math.Abs(vm.MeasuredVoltage - 220.0) <= 3.0, $"Suite 5B: KDE ở nấc RN phải đo ~220V (thực tế: {vm.MeasuredVoltage}V).");
            engine.Stop();

            // 6. Kiểm tra Module Bàn trượt Động cơ & 2 Công tắc hành trình (LS1 Trái & LS2 Phải) chạy thuận/nghịch tự động!
            var track = new MotorLinearTrackComponent { InitialPosition = TrackInitialPosition.LeftAtLS1, TravelDurationSeconds = 2.0 };
            track.ApplyInitialPosition();
            Assert(track.IsLs1Actuated && !track.IsLs2Actuated, "Suite 6: Con trượt ban đầu ở trái phải gạt LS1.");
            var fwdTrackWires = new List<WireModel>
            {
                new(src3.L1Terminal, track.U1, WireColorPreset.Red_L1_DCPlus),
                new(src3.L2Terminal, track.V1, WireColorPreset.Yellow_L2),
                new(src3.L3Terminal, track.W1, WireColorPreset.Blue_L3)
            };
            engine.BindCircuit([src3, track], fwdTrackWires);
            engine.Start();
            for (int i = 0; i < 45; i++) engine.StepSimulation(0.05); // 2.25s > 2.0s -> chạm đầu phải LS2!
            Assert(!track.IsLs1Actuated && track.IsLs2Actuated && track.CarriagePosition >= 0.99,
                $"Suite 6: Chạy thuận hết hành trình phải chạm và gạt LS2 (Pos={track.CarriagePosition:0.00}).");
            engine.Stop();

            // Đảo 2 pha L2 <-> L3 chạy ngược từ LS2 về LS1
            track.InitialPosition = TrackInitialPosition.RightAtLS2;
            track.ApplyInitialPosition();
            var revTrackWires = new List<WireModel>
            {
                new(src3.L1Terminal, track.U1, WireColorPreset.Red_L1_DCPlus),
                new(src3.L3Terminal, track.V1, WireColorPreset.Blue_L3),
                new(src3.L2Terminal, track.W1, WireColorPreset.Yellow_L2)
            };
            engine.BindCircuit([src3, track], revTrackWires);
            engine.Start();
            for (int i = 0; i < 45; i++) engine.StepSimulation(0.05);
            Assert(track.IsLs1Actuated && !track.IsLs2Actuated && track.CarriagePosition <= 0.01,
                $"Suite 6: Đảo chiều pha phải kéo con trượt về chạm LS1 (Pos={track.CarriagePosition:0.00}).");
            engine.Stop();

            // 7. Kiểm tra Nút rẽ nhánh dây (Wire T-Junction): Tách dây -> truyền điện đồng thời 2 nhánh -> JSON round-trip -> xóa nhánh tự gộp dây!
            var testWin = new MainWindow();
            var l1 = new PilotLightComponent(PilotLightColor.Green) { X = 120, Y = 260 };
            var l2 = new PilotLightComponent(PilotLightColor.Yellow) { X = 320, Y = 260 };
            var srcT = new Ac1PhaseSourceComponent { X = 120, Y = 60 };
            var wMain = new WireModel(srcT.LineTerminal, l1.X1, WireColorPreset.Red_L1_DCPlus);
            var wN1 = new WireModel(srcT.NeutralTerminal, l1.X2, WireColorPreset.Black_N_DCMinus);
            var wN2 = new WireModel(srcT.NeutralTerminal, l2.X2, WireColorPreset.Black_N_DCMinus);
            testWin.WiringCanvas.LoadCircuit([srcT, l1, l2], [wMain, wN1, wN2], autoFit: false, raiseModified: false);

            // Tách dây wMain tại giữa và rẽ nhánh sang đèn l2!
            var junc = testWin.WiringCanvas.SplitWireAtPoint(wMain, new Point(140, 200), 0);
            var wBranch = new WireModel(junc.NodeTerminal, l2.X1, WireColorPreset.Red_L1_DCPlus);
            var allWiresWithBranch = testWin.WiringCanvas.Wires.Append(wBranch).ToList();
            testWin.WiringCanvas.LoadCircuit(testWin.WiringCanvas.Components.ToList(), allWiresWithBranch, autoFit: false, raiseModified: false);

            engine.BindCircuit(testWin.WiringCanvas.Components, testWin.WiringCanvas.Wires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(l1.IsLit && l2.IsLit, "Suite 7: Rẽ nhánh T-Junction phải cấp điện đồng thời sáng cả 2 đèn!");
            engine.Stop();

            // Kiểm tra JSON round-trip giữ nguyên WireJunctionComponent
            string jJson = CircuitSerializer.SerializeToJsonString(testWin.WiringCanvas.Components, testWin.WiringCanvas.Wires, "TJunctionTest");
            var (jComps, jWires, _) = CircuitSerializer.DeserializeFromJsonString(jJson);
            Assert(jComps.OfType<WireJunctionComponent>().Count() == 1 && jWires.Count == 5,
                $"Suite 7: Lưu/Mở JSON phải giữ trọn vẹn nút T-Junction (J={jComps.OfType<WireJunctionComponent>().Count()}, W={jWires.Count}).");

            // Xóa dây nhánh -> Tự động gộp 2 đoạn thẳng nối tiếp và dọn sạch Junction Dot!
            testWin.WiringCanvas.DeleteWire(wBranch);
            Assert(!testWin.WiringCanvas.Components.OfType<WireJunctionComponent>().Any() && testWin.WiringCanvas.Wires.Count == 3,
                $"Suite 7: Xóa nhánh T-Junction phải tự động gộp liền lại sợi dây gốc và xóa Junction Dot (J={testWin.WiringCanvas.Components.OfType<WireJunctionComponent>().Count()}, W={testWin.WiringCanvas.Wires.Count}).");
            testWin.Close();

            // 8. Kiểm tra toàn diện v1.2: Cảm biến 2 dây AC/DC (sụt áp 3.5V AC / 2.5V DC, phân cực DC), Xi-lanh D-A93, KSD301, Phao nước, Preset 4 & Lỗi đấu 2 dây không qua tải!
            // 8A. Preset 4: Cảm biến tiệm cận 2 dây AC 220V -> Rơ-le K1 + Voltmeter (216.5V) + Đèn H1
            var p4Def = PresetCircuitFactory.Presets.Single(p => p.Key == "PRESET_2WIRE_AC_RELAY");
            var (p4Comps, p4Wires) = p4Def.Builder();
            var p4Sensor = p4Comps.OfType<IndustrialSensorComponent>().Single();
            var p4Relay = p4Comps.OfType<IntermediateRelayComponent>().Single();
            var p4Vm = p4Comps.OfType<VoltmeterComponent>().Single();
            var p4Lamp = p4Comps.OfType<PilotLightComponent>().Single();
            Assert(p4Sensor.WiringMode == SensorWiringMode.TwoWire_AC && p4Sensor.Terminals.Count == 2 && p4Sensor.BkOut1 is null,
                "Suite 8A: Cảm biến 2 dây AC trong Preset 4 phải chỉ có đúng 2 chân BN và BU.");
            engine.BindCircuit(p4Comps, p4Wires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(!p4Relay.IsCoilEnergized && p4Vm.MeasuredVoltage < 1.0 && !p4Lamp.IsLit,
                "Suite 8A: Khi chưa có vật trước cảm biến 2 dây AC, Rơ-le K1 và Đèn H1 phải tắt.");
            p4Sensor.IsTargetDetected = true;
            engine.StepSimulation(0.05);
            engine.StepSimulation(0.05); // Tick kế để tiếp điểm K1 đóng cấp đèn H1
            Assert(p4Relay.IsCoilEnergized && p4Lamp.IsLit && Math.Abs(p4Vm.MeasuredVoltage - 216.5) <= 0.2,
                $"Suite 8A: Cảm biến 2 dây AC tác động phải hút K1, sáng H1 và sụt áp 3.5V -> Voltmeter đo ~216.5V (thực tế: {p4Vm.MeasuredVoltage:0.0}V).");
            engine.Stop();

            // 8B. Cảm biến 2 dây DC 24V: Đúng cực (+ vào BN, tải ra BU -> 21.5V) vs Ngược cực (không dẫn, IsReversePolarity=true)
            var dc24 = new DcSourceComponent();
            dc24.SetVoltage(24.0);
            var sens2Dc = new IndustrialSensorComponent(SensorKind.Capacitive) { IsTargetDetected = true };
            sens2Dc.SetWiringMode(SensorWiringMode.TwoWire_DC);
            var lamp24 = new PilotLightComponent(PilotLightColor.Green) { VoltageRating = CoilVoltageRating.DC_24V };
            var vmDc = new VoltmeterComponent { MeasureKind = CurrentKind.DC, Range = VoltmeterRange.Range_50V };
            var dcFwdWires = new List<WireModel>
            {
                new(dc24.PlusTerminal, sens2Dc.BnPlus, WireColorPreset.Red_L1_DCPlus),
                new(sens2Dc.BuMinus, lamp24.X1, WireColorPreset.Yellow_L2),
                new(lamp24.X2, dc24.MinusTerminal, WireColorPreset.Black_N_DCMinus),
                new(sens2Dc.BuMinus, vmDc.V1, WireColorPreset.Red_L1_DCPlus),
                new(dc24.MinusTerminal, vmDc.V2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([dc24, sens2Dc, lamp24, vmDc], dcFwdWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(lamp24.IsLit && !sens2Dc.IsReversePolarity && Math.Abs(vmDc.MeasuredVoltage - 21.5) <= 0.2,
                $"Suite 8B (Đúng cực DC): Cảm biến 2 dây DC 24V phải sáng tải và sụt áp 2.5V -> đo ~21.5V (thực tế: {vmDc.MeasuredVoltage:0.0}V).");
            engine.Stop();

            // Đấu ngược cực DC (+ vào BU, BN ra tải) -> Không dẫn & báo ngược cực!
            var dcRevWires = new List<WireModel>
            {
                new(dc24.PlusTerminal, sens2Dc.BuMinus, WireColorPreset.Red_L1_DCPlus),
                new(sens2Dc.BnPlus, lamp24.X1, WireColorPreset.Yellow_L2),
                new(lamp24.X2, dc24.MinusTerminal, WireColorPreset.Black_N_DCMinus),
                new(sens2Dc.BnPlus, vmDc.V1, WireColorPreset.Red_L1_DCPlus),
                new(dc24.MinusTerminal, vmDc.V2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([dc24, sens2Dc, lamp24, vmDc], dcRevWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(!lamp24.IsLit && sens2Dc.IsReversePolarity && vmDc.MeasuredVoltage < 0.5,
                $"Suite 8B (Ngược cực DC): Đấu ngược cực cảm biến 2 dây DC phải chặn dẫn điện (Rev={sens2Dc.IsReversePolarity}, V={vmDc.MeasuredVoltage:0.0}V).");
            engine.Stop();

            // 8C. Kiểm tra 3 thiết bị 2 dây mới: Cảm biến xi-lanh SMC D-A93, Công tắc nhiệt KSD301 & Phao mức nước 2 dây
            var reed = new CylinderReedSwitchComponent();
            var ksd = new ThermalSwitchComponent { IsNormallyClosed = true };
            var flt = new FloatSwitchComponent { OperatingMode = FloatSwitchMode.WaterSupply, IsWaterFull = false };
            var hReed = new PilotLightComponent(PilotLightColor.Green);
            var hKsd = new PilotLightComponent(PilotLightColor.Yellow);
            var hFlt = new PilotLightComponent(PilotLightColor.Red);
            var new2Wires = new List<WireModel>
            {
                new(ac1.LineTerminal, reed.PinBn, WireColorPreset.Red_L1_DCPlus),
                new(reed.PinBu, hReed.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hReed.X2, WireColorPreset.Black_N_DCMinus),

                new(ac1.LineTerminal, ksd.Pin1, WireColorPreset.Red_L1_DCPlus),
                new(ksd.Pin2, hKsd.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hKsd.X2, WireColorPreset.Black_N_DCMinus),

                new(ac1.LineTerminal, flt.PinCom, WireColorPreset.Red_L1_DCPlus),
                new(flt.PinOut, hFlt.X1, WireColorPreset.Red_L1_DCPlus),
                new(ac1.NeutralTerminal, hFlt.X2, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([ac1, reed, ksd, flt, hReed, hKsd, hFlt], new2Wires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(!hReed.IsLit && hKsd.IsLit && hFlt.IsLit,
                "Suite 8C: Ban đầu D-A93(NO) tắt, KSD301(NC bình thường) sáng, Phao(Cấp nước - Cạn) sáng.");
            reed.IsMagnetDetected = true;
            ksd.ToggleOverheat();
            flt.ToggleWaterLevel(); // Đầy nước -> ngắt bơm cấp
            engine.StepSimulation(0.05);
            Assert(hReed.IsLit && !hKsd.IsLit && !hFlt.IsLit,
                "Suite 8C: Sau khi kích từ D-A93, quá nhiệt KSD301 và đầy nước Phao phải đảo trạng thái tương ứng!");
            engine.Stop();

            // 8D. Phát hiện lỗi đấu cảm biến 2 dây trực tiếp vào nguồn KHÔNG QUA TẢI -> Cảnh báo đỏ, đánh dấu DAMAGED! và nhảy MCB!
            var mcbProt = new Mcb1PhaseComponent { IsOn = true };
            var badSens = new IndustrialSensorComponent(SensorKind.Inductive) { IsTargetDetected = true };
            badSens.SetWiringMode(SensorWiringMode.TwoWire_AC);
            var shortWires = new List<WireModel>
            {
                new(ac1.LineTerminal, mcbProt.In1, WireColorPreset.Red_L1_DCPlus),
                new(mcbProt.Out2, badSens.BnPlus, WireColorPreset.Red_L1_DCPlus),
                new(badSens.BuMinus, ac1.NeutralTerminal, WireColorPreset.Black_N_DCMinus)
            };
            engine.BindCircuit([ac1, mcbProt, badSens], shortWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(engine.ActiveFault is not null &&
                   engine.ActiveFault.Title == LocalizationManager.Get("Str.Fault.TwoWireNoLoadShort") &&
                   badSens.IsDamaged && mcbProt.IsTripped,
                $"Suite 8D: Đấu cảm biến 2 dây trực tiếp L-N không qua tải phải phát cảnh báo lỗi 2 dây, hỏng cảm biến (DAMAGED={badSens.IsDamaged}) và nhảy MCB (Trip={mcbProt.IsTripped})!");
            badSens.RepairDevice();
            Assert(!badSens.IsDamaged, "Suite 8D: Thay cảm biến mới phải xóa trạng thái DAMAGED.");
            engine.Stop();

            // 9. Kiểm tra toàn diện v1.3: PLC (14 DI / 10 DQ / 2 AI), Trình biên dịch Ladder, PNP/NPN 1M, Preset 5 (TON + %MW), Counter, Math & JSON Round-Trip!
            // 9A. Kiểm tra phần cứng 32 chân chuẩn PLC (14 DI / 10 DQ / 2 AI)
            var plcCheck = new PlcControllerComponent();
            Assert(plcCheck.Terminals.Count == 32 && plcCheck.DiTerminals.Length == 14 && plcCheck.DqTerminals.Length == 10,
                $"Suite 9A: PLC phải có đủ 32 chân (14 DI, 10 DQ, 2 AI, nguồn L+/M/PE/1M, phụ L+/M). Thực tế: {plcCheck.Terminals.Count}");

            // 9B. Kiểm tra Compiler (bắt lỗi nhánh hở, sai địa chỉ, trùng %DB, sai PT; và biên dịch sạch 0 lỗi cho Preset 5)
            var badProg = new PlcProgramModel();
            var badNw1 = new LadderNetwork { Title = "Open Branch" };
            badNw1.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.ContactNO, Address = "%I2.0" }); // Ngoài dải + không có cuộn hút!
            badProg.Networks.Add(badNw1);
            var badNw2 = new LadderNetwork { Title = "Duplicate DB & Bad PT" };
            badNw2.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.TimerTON, Address = "%DB1", Param1 = "T#2s" });
            badProg.Networks.Add(badNw2);
            var badNw3 = new LadderNetwork { Title = "Dup DB" };
            badNw3.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.TimerTON, Address = "%DB1", Param1 = "BAD_TIME" });
            badProg.Networks.Add(badNw3);
            var badRes = PlcProgramCompiler.Compile(badProg);
            Assert(!badRes.Success && badRes.ErrorCount >= 4,
                $"Suite 9B: Compiler phải bắt đầy đủ lỗi nhánh hở, địa chỉ ngoài dải, trùng %DB1 và sai định dạng PT (Errors={badRes.ErrorCount}).");

            var p5Prog = PresetCircuitFactory.BuildSequentialLightsProgram();
            var p5Res = PlcProgramCompiler.Compile(p5Prog);
            Assert(p5Res.Success && p5Res.ErrorCount == 0 && p5Res.WarningCount == 0,
                $"Suite 9B: Chương trình Preset 5 phải biên dịch sạch 0 lỗi, 0 cảnh báo (E={p5Res.ErrorCount}, W={p5Res.WarningCount}).");

            // 9C. Kiểm tra NPN (1M nối +24V, I0.0 nối 0V -> DI[0] = true!)
            var npnPsu = new DcSourceComponent();
            npnPsu.SetVoltage(24.0);
            var npnPlc = new PlcControllerComponent();
            var npnWires = new List<WireModel>
            {
                new(npnPsu.PlusTerminal, npnPlc.SupplyLPlus, WireColorPreset.Red_L1_DCPlus),
                new(npnPsu.MinusTerminal, npnPlc.SupplyM, WireColorPreset.Black_N_DCMinus),
                new(npnPsu.PlusTerminal, npnPlc.InputCommon1M, WireColorPreset.Red_L1_DCPlus), // 1M = +24V (NPN mode)
                new(npnPsu.MinusTerminal, npnPlc.DiTerminals[0], WireColorPreset.Black_N_DCMinus) // I0.0 = 0V -> ACTIVE!
            };
            engine.BindCircuit([npnPsu, npnPlc], npnWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(npnPlc.IsPowered && npnPlc.Runtime.Di[0], "Suite 9C: Chế độ 1M=+24V (NPN) phải nhận tín hiệu 0V tại I0.0!");
            engine.Stop();

            // 9D. Kiểm tra Preset 5 chạy thực tế: Nhấn START -> Đèn H1 sáng (MW2=1) -> sau 3s sang H2 (MW2=2) -> sau 3s sang H3 (MW2=3) -> quay lại H1 -> Nhấn STOP tắt toàn bộ!
            var p5Def = PresetCircuitFactory.Presets.Single(p => p.Key == "PRESET_PLC_SEQ");
            var (p5Comps, p5Wires) = p5Def.Builder();
            var p5Plc = p5Comps.OfType<PlcControllerComponent>().Single();
            var p5Start = p5Comps.OfType<PushButtonComponent>().Single(b => b.DisplayName == "START");
            var p5Stop = p5Comps.OfType<PushButtonComponent>().Single(b => b.DisplayName == "STOP");
            var p5H1 = p5Comps.OfType<PilotLightComponent>().Single(h => h.DisplayName.StartsWith("H1"));
            var p5H2 = p5Comps.OfType<PilotLightComponent>().Single(h => h.DisplayName.StartsWith("H2"));
            var p5H3 = p5Comps.OfType<PilotLightComponent>().Single(h => h.DisplayName.StartsWith("H3"));

            engine.BindCircuit(p5Comps, p5Wires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(p5Plc.IsPowered && !p5H1.IsLit && !p5H2.IsLit && !p5H3.IsLit,
                "Suite 9D: Trước khi nhấn START, cả 3 đèn tuần tự phải tắt.");

            // Nhấn rồi nhả nút START -> tự giữ %M10.0 và bật bước 1 (H1)
            p5Start.IsPressed = true;
            engine.StepSimulation(0.05);
            p5Start.IsPressed = false;
            engine.StepSimulation(0.05);
            engine.StepSimulation(0.05);
            Assert(p5Plc.Runtime.ReadBit("%M10.0") && p5Plc.Runtime.ReadWordOrConstant("%MW20") == 1 && p5H1.IsLit && !p5H2.IsLit && !p5H3.IsLit,
                $"Suite 9D: Sau nhấn START phải tự giữ và sáng H1 (MW20={p5Plc.Runtime.ReadWordOrConstant("%MW20")}, H1={p5H1.IsLit}).");

            // Chờ 3.15s (63 tick x 50ms) -> chuyển sang đèn H2 (%MW20 = 2)
            for (int t = 0; t < 63; t++) engine.StepSimulation(0.05);
            Assert(p5Plc.Runtime.ReadWordOrConstant("%MW20") == 2 && !p5H1.IsLit && p5H2.IsLit && !p5H3.IsLit,
                $"Suite 9D: Sau 3 giây phải chuyển sang đèn H2 (MW20={p5Plc.Runtime.ReadWordOrConstant("%MW20")}, H2={p5H2.IsLit}).");

            // Chờ thêm 3.15s -> chuyển sang đèn H3 (%MW20 = 3)
            for (int t = 0; t < 63; t++) engine.StepSimulation(0.05);
            Assert(p5Plc.Runtime.ReadWordOrConstant("%MW20") == 3 && !p5H1.IsLit && !p5H2.IsLit && p5H3.IsLit,
                $"Suite 9D: Sau 6 giây phải chuyển sang đèn H3 (MW20={p5Plc.Runtime.ReadWordOrConstant("%MW20")}, H3={p5H3.IsLit}).");

            // Chờ thêm 3.15s -> quay vòng về H1 (%MW20 = 1)
            for (int t = 0; t < 63; t++) engine.StepSimulation(0.05);
            Assert(p5Plc.Runtime.ReadWordOrConstant("%MW20") == 1 && p5H1.IsLit && !p5H2.IsLit && !p5H3.IsLit,
                $"Suite 9D: Sau 9 giây phải quay vòng về đèn H1 (MW20={p5Plc.Runtime.ReadWordOrConstant("%MW20")}, H1={p5H1.IsLit}).");

            // Nhấn STOP -> dừng và tắt toàn bộ đèn
            p5Stop.IsPressed = true;
            engine.StepSimulation(0.05);
            engine.StepSimulation(0.05);
            p5Stop.IsPressed = false;
            engine.StepSimulation(0.05);
            Assert(!p5Plc.Runtime.ReadBit("%M10.0") && p5Plc.Runtime.ReadWordOrConstant("%MW20") == 0 && !p5H1.IsLit && !p5H2.IsLit && !p5H3.IsLit,
                "Suite 9D: Nhấn STOP phải xóa %M10.0, đặt %MW20=0 và tắt toàn bộ 3 đèn!");
            engine.Stop();

            // 9E. Kiểm tra JSON round-trip lưu & mở lại nguyên vẹn chương trình Ladder + Tag Table của PLC
            string plcJson = CircuitSerializer.SerializeToJsonString(p5Comps, p5Wires, "PlcPreset5Test");
            var (rtComps, rtWires, _) = CircuitSerializer.DeserializeFromJsonString(plcJson);
            var rtPlc = rtComps.OfType<PlcControllerComponent>().Single();
            Assert(rtPlc.DraftProgram.Networks.Count == p5Plc.DraftProgram.Networks.Count &&
                   rtPlc.DraftProgram.Tags.Count == p5Plc.DraftProgram.Tags.Count &&
                   rtWires.Count == p5Wires.Count,
                $"Suite 9E: Lưu/Mở JSON phải giữ nguyên vẹn {p5Plc.DraftProgram.Networks.Count} Network, {p5Plc.DraftProgram.Tags.Count} Tag và {p5Wires.Count} dây đấu của PLC!");

            // 9F. Kiểm tra đầy đủ 13 nhóm hàm/lệnh chuẩn IEC (10 nhóm cơ bản + Extended + Technology + Communication)
            Assert(PlcInstructionCatalog.Groups.Count == 13 && PlcInstructionCatalog.All.Count >= 115,
                $"Suite 9F: Danh mục lệnh PLC phải có đủ 13 nhóm và >= 115 lệnh (thực tế: {PlcInstructionCatalog.Groups.Count} nhóm, {PlcInstructionCatalog.All.Count} lệnh).");
            foreach (string lang in new[] { "vi", "en" })
            {
                LocalizationManager.SetLanguage(lang);
                foreach (var meta in PlcInstructionCatalog.All)
                {
                    string d = PlcInstructionCatalog.GetDescription(meta);
                    Assert(!string.IsNullOrWhiteSpace(d) && !d.StartsWith('['),
                        $"Suite 9F ({lang}): Thiếu mô tả cho lệnh {meta.Symbol} ({meta.DescKey}).");
                }
            }
            LocalizationManager.SetLanguage("vi");
            Assert(PlcInstructionCatalog.TryResolveByName("NORM_X", out var resKind) && resKind == LadderElementKind.NormX &&
                   PlcInstructionCatalog.TryResolveByName("ROL", out var rolKind) && rolKind == LadderElementKind.RotateLeft,
                "Suite 9F: Empty box [F8] phải phân giải đúng tên lệnh NORM_X và ROL!");

            // Kiểm tra Compiler bắt lỗi JMP tới LABEL không tồn tại & vòng lặp nhảy vô hạn
            var jmpErrProg = new PlcProgramModel();
            var jNw1 = new LadderNetwork { Title = "Missing label" };
            jNw1.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Jump, Address = "NO_SUCH_LBL" });
            var jNw2 = new LadderNetwork { Title = "Infinite loop" };
            jNw2.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Label, Address = "LOOP1" });
            jNw2.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Jump, Address = "LOOP1" });
            jmpErrProg.Networks.AddRange([jNw1, jNw2]);
            var jmpErrRes = PlcProgramCompiler.Compile(jmpErrProg);
            Assert(!jmpErrRes.Success && jmpErrRes.ErrorCount >= 2,
                $"Suite 9F: Compiler phải bắt lỗi nhảy tới LABEL không tồn tại & vòng lặp vô hạn (Errors={jmpErrRes.ErrorCount}).");

            // Kiểm tra thực thi xuyên suốt các nhóm lệnh (SET_BF, IN_Range, CALCULATE, NORM_X + SCALE_X, GATHER, SWAP, DECO, ENCO, SHL, ROR, JMP/LABEL)
            var fullProg = new PlcProgramModel();
            var nwSetBf = new LadderNetwork { Title = "SET_BF Bit Field" };
            nwSetBf.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.SetBitField, Address = "%M30.0", Param1 = "4" }); // Nhóm 1: M30.0..M30.3 = 1
            var nwAll = new LadderNetwork { Title = "All Groups Runtime Test" };
            nwAll.MainBranch.Nodes.AddRange([
                new LadderNode { Kind = LadderElementKind.Calculate, DataType = "Int", Param1 = "10", Param2 = "5", ExtraParam = "IN1 * 2 + IN2", OutputAddress = "%MW10" }, // Nhóm 5: MW10 = 25
                new LadderNode { Kind = LadderElementKind.InRange, DataType = "Int", Param1 = "%MW10", Param2 = "0", ExtraParam = "50" }, // Nhóm 4: 25 in [0..50] -> true
                new LadderNode { Kind = LadderElementKind.NormX, DataType = "Int", Param1 = "13824", Param2 = "0", ExtraParam = "27648", OutputAddress = "%MD40" }, // Nhóm 7: 0.5
                new LadderNode { Kind = LadderElementKind.ScaleX, DataType = "Real", Param1 = "%MD40", Param2 = "0.0", ExtraParam = "100.0", OutputAddress = "%MD44" }, // Nhóm 7: 50.0
                new LadderNode { Kind = LadderElementKind.Gather, Param1 = "%M30.0", Param2 = "4", OutputAddress = "%MW12" }, // Nhóm 6: 0b1111 = 15
                new LadderNode { Kind = LadderElementKind.Swap, DataType = "Word", Param1 = "258", OutputAddress = "%MW14" },             // Nhóm 6: 0x0102 -> 0x0201 = 513
                new LadderNode { Kind = LadderElementKind.WordDeco, DataType = "Word", Param1 = "3", OutputAddress = "%MW16" },           // Nhóm 9: 1 << 3 = 8
                new LadderNode { Kind = LadderElementKind.WordEnco, DataType = "Word", Param1 = "%MW16", OutputAddress = "%MW18" },       // Nhóm 9: bit 3 -> 3
                new LadderNode { Kind = LadderElementKind.ShiftLeft, DataType = "Word", Param1 = "1", Param2 = "4", OutputAddress = "%MW20" }, // Nhóm 10: 16
                new LadderNode { Kind = LadderElementKind.RotateRight, DataType = "Word", Param1 = "1", Param2 = "1", OutputAddress = "%MW22" }, // Nhóm 10: 0x8000 = 32768
                new LadderNode { Kind = LadderElementKind.Jump, Address = "END_SKIP" }                                 // Nhóm 8: nhảy qua Network 3!
            ]);
            var nwSkipped = new LadderNetwork { Title = "Must Be Skipped By JMP" };
            nwSkipped.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Move, Param1 = "999", OutputAddress = "%MW24" });
            var nwEnd = new LadderNetwork { Title = "Target Label" };
            nwEnd.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Label, Address = "END_SKIP" });
            nwEnd.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.Move, Param1 = "77", OutputAddress = "%MW26" });
            fullProg.Networks.AddRange([nwSetBf, nwAll, nwSkipped, nwEnd]);

            var fullComp = PlcProgramCompiler.Compile(fullProg);
            Assert(fullComp.Success && fullComp.ErrorCount == 0,
                $"Suite 9F: Chương trình kiểm thử các nhóm lệnh phải biên dịch 0 lỗi (Errors={fullComp.ErrorCount}: {string.Join("; ", fullComp.Diagnostics.Select(d => d.Message))}).");

            var rtEngine = new PlcRuntimeEngine();
            rtEngine.ExecuteScanCycle(fullProg, 0.05);
            Assert(rtEngine.ReadWordOrConstant("%MW10") == 25 &&
                   Math.Abs(rtEngine.ReadNumber("%MD40", PlcDataType.Real) - 0.5) < 1e-3 &&
                   Math.Abs(rtEngine.ReadNumber("%MD44", PlcDataType.Real) - 50.0) < 1e-3 &&
                   rtEngine.ReadWordOrConstant("%MW12") == 15 &&
                   rtEngine.ReadWordOrConstant("%MW14") == 513 &&
                   rtEngine.ReadWordOrConstant("%MW16") == 8 &&
                   rtEngine.ReadWordOrConstant("%MW18") == 3 &&
                   rtEngine.ReadWordOrConstant("%MW20") == 16 &&
                   rtEngine.ReadTypedValue("%MW22", PlcDataType.Word).AsRawUInt32 == 32768 &&
                   rtEngine.ReadWordOrConstant("%MW24") == 0 &&
                   rtEngine.ReadWordOrConstant("%MW26") == 77,
                $"Suite 9F: Kết quả thực thi các nhóm lệnh sai (MW10={rtEngine.ReadWordOrConstant("%MW10")}, MD44={rtEngine.ReadNumber("%MD44", PlcDataType.Real)}, MW12={rtEngine.ReadWordOrConstant("%MW12")}, MW24={rtEngine.ReadWordOrConstant("%MW24")}, MW26={rtEngine.ReadWordOrConstant("%MW26")}).");

            // 10. Kiểm tra cửa sổ nổi PlcLadderWindow (MinWidth 680, MinHeight 460, ShowInTaskbar)
            var ladderWinCheck = new WiringSim.UI.Dialogs.PlcLadderWindow();
            Assert(ladderWinCheck.MinWidth == 680 && ladderWinCheck.MinHeight == 460 && ladderWinCheck.ShowInTaskbar && !ladderWinCheck.LadderEditor.ShowEmbeddedHeader,
                "Suite 10: PlcLadderWindow phải là cửa sổ nổi MinWidth=680, MinHeight=460, ShowInTaskbar=true và ẩn header trùng lặp.");
            ladderWinCheck.ForceClose();

            // 11. Kiểm tra nâng cấp TIA Portal V21: Xóa sạch thương hiệu hãng, PLC Tags auto-increment + Address Picker, Call options & Truy xuất thuộc tính DB ("TD11".Q)!
            string[] forbiddenBrands = ["S7-1200", "CPU 1214C", "SIMATIC", "SIEMENS"];
            foreach (var dict in new[] { viDict, enDict })
            {
                foreach (var kvp in dict)
                {
                    foreach (string brand in forbiddenBrands)
                        Assert(!kvp.Value.Contains(brand, StringComparison.OrdinalIgnoreCase),
                            $"Suite 11A: Còn sót thương hiệu '{brand}' trong key '{kvp.Key}': '{kvp.Value}'!");
                }
            }
            foreach (var desc in ComponentRegistry.Items)
            {
                foreach (string brand in forbiddenBrands)
                    Assert(!desc.Title.Contains(brand, StringComparison.OrdinalIgnoreCase) && !desc.Subtitle.Contains(brand, StringComparison.OrdinalIgnoreCase),
                        $"Suite 11A: Còn sót thương hiệu '{brand}' trong ComponentRegistry '{desc.TypeKey}'!");
            }

            // 11B. Kiểm tra tự động thêm % và tăng địa chỉ tuần tự theo kiểu dữ liệu + Address Picker
            Assert(PlcAddressHelper.NormalizeAddress("I0.0") == "%I0.0" &&
                   PlcAddressHelper.NormalizeAddress("q0.1") == "%Q0.1" &&
                   PlcAddressHelper.ComputeNextAddress("%I0.0", "Bool") == "%I0.1" &&
                   PlcAddressHelper.ComputeNextAddress("%I0.7", "Bool") == "%I1.0" &&
                   PlcAddressHelper.ComputeNextAddress("Q0.0", "Bool") == "%Q0.1" &&
                   PlcAddressHelper.ComputeNextAddress("%MB0", "Byte") == "%MB1" &&
                   PlcAddressHelper.ComputeNextAddress("%MW0", "Int") == "%MW2" &&
                   PlcAddressHelper.ComputeNextAddress("%MW2", "Word") == "%MW4" &&
                   PlcAddressHelper.ComputeNextAddress("%MD0", "Real") == "%MD4" &&
                   PlcAddressHelper.ComputeNextAddress("%MD4", "Time") == "%MD8" &&
                   PlcAddressHelper.BuildAddress("Q", "Bit", 0, 3) == "%Q0.3" &&
                   PlcAddressHelper.BuildAddress("M", "Word", 6, 0) == "%MW6",
                "Suite 11B: Logic chuẩn hóa & tự động tăng địa chỉ PLC Tags (Bool/Byte/Int/Word/DInt/Real/Time) không khớp chuẩn TIA Portal V21!");

            // 11C. Kiểm tra hộp thoại Call options
            var callOptCheck = new WiringSim.UI.Dialogs.PlcCallOptionsDialog("TON", "IEC_Timer_0_DB", 2);
            Assert(callOptCheck.SelectedDbName == "IEC_Timer_0_DB" && callOptCheck.SelectedDbNumber == 2 && callOptCheck.IsAutomaticMode,
                "Suite 11C: Hộp thoại Call options phải mặc định Automatic với tên IEC_Timer_0_DB và số DB kế tiếp!");
            callOptCheck.Close();

            // 11D. Kiểm tra truy xuất thuộc tính DB bằng ký hiệu ("TD11".Q) và bắt lỗi <???> chưa gán DB!
            var dbSymProg = new PlcProgramModel
            {
                Tags =
                [
                    new PlcTagEntry { Name = "ON/OFF", Address = "%I0.0", DataType = "Bool" },
                    new PlcTagEntry { Name = "LAMP_OUT", Address = "%Q0.0", DataType = "Bool" },
                    new PlcTagEntry { Name = "TD11", Address = "%DB2", DataType = "IEC_Timer" }
                ]
            };
            var dbNw1 = new LadderNetwork { Title = "Timer DB TD11" };
            dbNw1.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.ContactNO, Address = "%I0.0", SymbolName = "ON/OFF" });
            dbNw1.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.TimerTON, Address = "%DB2", SymbolName = "TD11", Param1 = "T#1s" });
            var dbNw2 = new LadderNetwork { Title = "Use \"TD11\".Q" };
            dbNw2.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.ContactNO, Address = "\"TD11\".Q", SymbolName = "\"TD11\".Q" });
            dbNw2.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.CoilOut, Address = "%Q0.0", SymbolName = "LAMP_OUT" });
            dbSymProg.Networks.AddRange([dbNw1, dbNw2]);

            var dbDisplayPair = dbSymProg.FormatDisplayPair("\"TD11\".Q", "\"TD11\".Q");
            Assert(dbDisplayPair.AbsoluteAddr == "%DB2.Q" && dbDisplayPair.QuotedSymbol == "\"TD11\".Q",
                $"Suite 11D: FormatDisplayPair cho \"TD11\".Q phải trả về ('%DB2.Q', '\"TD11\".Q') (thực tế: {dbDisplayPair}).");

            var dbSymCompile = PlcProgramCompiler.Compile(dbSymProg);
            Assert(dbSymCompile.Success && dbSymCompile.ErrorCount == 0,
                $"Suite 11D: Chương trình dùng tiếp điểm \"TD11\".Q phải biên dịch 0 lỗi (Errors={dbSymCompile.ErrorCount}: {string.Join("; ", dbSymCompile.Diagnostics.Select(d => d.Message))}).");

            var dbRt = new PlcRuntimeEngine();
            dbRt.Di[0] = true;
            for (int t = 0; t < 10; t++) dbRt.ExecuteScanCycle(dbSymProg, 0.05); // 0.5s < 1.0s
            Assert(!dbRt.Dq[0], "Suite 11D: Trước 1s, tiếp điểm \"TD11\".Q phải chưa tác động (%Q0.0 = 0).");
            for (int t = 0; t < 14; t++) dbRt.ExecuteScanCycle(dbSymProg, 0.05); // 1.2s >= 1.0s
            Assert(dbRt.Dq[0], "Suite 11D: Sau 1s, tiếp điểm \"TD11\".Q phải tự đóng và bật %Q0.0 = 1!");

            var unassignedProg = new PlcProgramModel();
            var uNw = new LadderNetwork { Title = "Unassigned DB" };
            uNw.MainBranch.Nodes.Add(new LadderNode { Kind = LadderElementKind.TimerTON, Address = "<???>", Param1 = "T#2s" });
            unassignedProg.Networks.Add(uNw);
            var unassignedRes = PlcProgramCompiler.Compile(unassignedProg);
            Assert(!unassignedRes.Success && unassignedRes.ErrorCount >= 1,
                "Suite 11D: Khối Timer có <???> chưa gán DB phải bị Compiler báo lỗi rõ ràng!");

            // 12. Kiểm tra toàn diện thiết bị mới MCCB 3 Pha (MCCB_3P): Đóng/cắt, nút TEST Trip, nhảy ngắn mạch & lưu/mở JSON
            LocalizationManager.SetLanguage("vi");
            var mccbCreated = ComponentRegistry.Create(MccbComponent.TypeId) as MccbComponent;
            Assert(mccbCreated is not null, "Suite 12: ComponentRegistry.Create('MCCB_3P') phải trả về MccbComponent.");
            Assert(MccbComponent.SupportedRatings.SequenceEqual([100, 160, 250, 400, 630]),
                "Suite 12: Dải dòng định mức MCCB phải là 100A, 160A, 250A, 400A, 630A.");
            Assert(mccbCreated!.Terminals.Count == 6 && mccbCreated.Terminals.All(t => (t.RelX % 20 == 0) && (t.RelY % 20 == 0)),
                "Suite 12: Cả 6 chân đấu nối MCCB 3P phải căn đúng bội số lưới 20px.");

            var ac3Mccb = new Ac3PhaseSourceComponent { DisplayName = "3P_MCCB" };
            var mccb = new MccbComponent { DisplayName = "QF_MCCB", RatedAmps = 400, IsOn = false };
            var motorMccb = new Motor3Phase3PinComponent { DisplayName = "M_MCCB" };
            var mccbWires = new List<WireModel>
            {
                new(ac3Mccb.L1Terminal, mccb.In1, WireColorPreset.Red_L1_DCPlus),
                new(ac3Mccb.L2Terminal, mccb.In3, WireColorPreset.Yellow_L2),
                new(ac3Mccb.L3Terminal, mccb.In5, WireColorPreset.Blue_L3),
                new(mccb.Out2, motorMccb.U1, WireColorPreset.Red_L1_DCPlus),
                new(mccb.Out4, motorMccb.V1, WireColorPreset.Yellow_L2),
                new(mccb.Out6, motorMccb.W1, WireColorPreset.Blue_L3)
            };
            engine.BindCircuit([ac3Mccb, mccb, motorMccb], mccbWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(motorMccb.RotationDirection == 0 && !mccb.Out2.IsEnergized, "Suite 12: Khi MCCB OFF, động cơ không được chạy.");

            // Đóng MCCB -> 3 pha dẫn điện, động cơ chạy
            mccb.ToggleManual();
            engine.StepSimulation(0.05);
            Assert(mccb.IsOn && !mccb.IsTripped && mccb.Out2.IsEnergized && motorMccb.RotationDirection != 0,
                "Suite 12: Khi đóng MCCB ON, cả 3 cực phải thông mạch và động cơ 3 pha phải chạy.");

            // Kiểm tra HitZone nút TEST & bấm nút TestTrip() -> nhảy TRIP tức thì, ngắt tải
            var mccbZones = new List<WiringSim.UI.Controls.ComponentHitZone>();
            var mccbVis = new DrawingVisual();
            using (var mdc = mccbVis.RenderOpen())
            {
                WiringSim.UI.Controls.ComponentRenderer.DrawComponent(mdc, mccb, false, false, null, null, true, 1.0, mccbZones);
            }
            Assert(mccbZones.Any(z => z.ActionId == "MCCB_TEST_TRIP") && mccbZones.Any(z => z.ActionId == "MCB_TOGGLE"),
                "Suite 12: MCCB phải cung cấp cả 2 vùng bấm MCCB_TEST_TRIP và MCB_TOGGLE.");

            mccb.TestTrip();
            engine.StepSimulation(0.05);
            Assert(mccb.IsTripped && !mccb.IsOn && !mccb.Out2.IsEnergized && motorMccb.RotationDirection == 0,
                "Suite 12: Sau khi bấm nút TEST, MCCB phải nhảy sang TRIP và ngắt hoàn toàn điện 3 pha.");
            engine.Stop();

            // Kiểm tra ngắn mạch 3 pha sau MCCB -> MCCB phải tự động nhảy TRIP bảo vệ
            var mccbSc = new MccbComponent { DisplayName = "QF_SC", RatedAmps = 250, IsOn = true };
            var scWires = new List<WireModel>
            {
                new(ac3Mccb.L1Terminal, mccbSc.In1, WireColorPreset.Red_L1_DCPlus),
                new(ac3Mccb.L2Terminal, mccbSc.In3, WireColorPreset.Yellow_L2),
                new(mccbSc.Out2, mccbSc.Out4, WireColorPreset.Red_L1_DCPlus) // Chập pha L1-L2 phía sau MCCB
            };
            engine.BindCircuit([ac3Mccb, mccbSc], scWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(mccbSc.IsTripped && !mccbSc.IsOn,
                "Suite 12: Khi xảy ra ngắn mạch phía sau MCCB 3P, MCCB phải tự động nhảy TRIP cắt nguồn!");
            engine.Stop();

            // Kiểm tra lưu / mở JSON cho MCCB 3P
            mccb.RatedAmps = 630;
            mccb.IsOn = true;
            mccb.IsTripped = false;
            string mccbJson = CircuitSerializer.SerializeToJsonString([ac3Mccb, mccb, motorMccb], mccbWires, "MCCB_Verify");
            var (loadedMccbComps, loadedMccbWires, _) = CircuitSerializer.DeserializeFromJsonString(mccbJson);
            var restoredMccb = loadedMccbComps.OfType<MccbComponent>().SingleOrDefault();
            Assert(restoredMccb is not null && restoredMccb.RatedAmps == 630 && restoredMccb.IsOn && loadedMccbWires.Count == 6,
                "Suite 12: Lưu/mở JSON cho MCCB 3P phải giữ nguyên RatedAmps=630A, trạng thái IsOn và đủ 6 dây nối.");

            // 13. Kiểm thử Công tắc trung gian 4 chân (SWITCH_4WAY), Công tắc hành trình mini (MICRO_SWITCH) & Cầu dao 1P (2 cực)
            var knife1P = new KnifeSwitchComponent(KnifeSwitchKind.SinglePhase2Pole) { DisplayName = "CD_1P" };
            Assert(knife1P.TopInputs.Count == 2 && knife1P.BottomTerminals.Count == 2,
                "Suite 13: Cầu dao 1P (SinglePhase2Pole) phải có đúng 2 cực trên và 2 cực dưới.");

            var sw4Reg = ComponentRegistry.Create(SwitchComponent.TypeIdFourWay) as SwitchComponent;
            Assert(sw4Reg is not null && sw4Reg.SwitchKind == SwitchKind.Intermediate_4Way && sw4Reg.Terminals.Count == 4,
                "Suite 13: SWITCH_4WAY tạo từ ComponentRegistry phải có đúng 4 chân (1, 2, 3, 4).");

            // Mạch cầu thang 3 vị trí: AC 1P -> S1 (2-way) -> S2 (4-way) -> S3 (2-way) -> Bóng đèn E27
            var acStair = new Ac1PhaseSourceComponent { DisplayName = "AC_STAIR" };
            var sw2A = new SwitchComponent(SwitchKind.TwoWay_Staircase) { DisplayName = "S1", Position = 1 }; // COM->L1
            var sw4Mid = new SwitchComponent(SwitchKind.Intermediate_4Way) { DisplayName = "S2", Position = 0 }; // 1-3 & 2-4
            var sw2B = new SwitchComponent(SwitchKind.TwoWay_Staircase) { DisplayName = "S3", Position = 1 }; // COM->L1
            var lampStair = new ResidentialLampComponent { DisplayName = "EL_STAIR" };
            List<WireModel> stairWires =
            [
                new(acStair.LineTerminal, sw2A.ComOrInTerminal!, WireColorPreset.Red_L1_DCPlus),
                new(sw2A.Out1Terminal!, sw4Mid.ComOrInTerminal!, WireColorPreset.Red_L1_DCPlus),   // L1 -> 1
                new(sw2A.Out2Terminal!, sw4Mid.Out1Terminal!, WireColorPreset.Yellow_L2),          // L2 -> 2
                new(sw4Mid.Out2Terminal!, sw2B.Out1Terminal!, WireColorPreset.Red_L1_DCPlus),      // 3 -> L1
                new(sw4Mid.Out3Terminal!, sw2B.Out2Terminal!, WireColorPreset.Yellow_L2),          // 4 -> L2
                new(sw2B.ComOrInTerminal!, lampStair.LineTerminal, WireColorPreset.Red_L1_DCPlus),
                new(acStair.NeutralTerminal, lampStair.NeutralTerminal, WireColorPreset.Black_N_DCMinus)
            ];
            engine.BindCircuit([acStair, sw2A, sw4Mid, sw2B, lampStair], stairWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(lampStair.IsLit, "Suite 13: Mạch cầu thang 3 vị trí ở trạng thái song song (1-3 & 2-4) phải sáng đèn.");
            sw4Mid.ToggleOrStep(); // Đảo chéo (1-4 & 2-3) -> ngắt mạch
            engine.StepSimulation(0.05);
            Assert(!lampStair.IsLit, "Suite 13: Bật công tắc 4 chân sang đảo chéo (1-4 & 2-3) phải tắt đèn.");
            sw2B.ToggleOrStep(); // Bật S3 sang L2 -> kín mạch qua 1-4 -> đèn sáng lại
            engine.StepSimulation(0.05);
            Assert(lampStair.IsLit, "Suite 13: Chuyển S3 sang nhánh L2 khi S2 đang đảo chéo phải làm đèn sáng trở lại.");
            engine.Stop();

            string sw4Json = CircuitSerializer.SerializeToJsonString([acStair, sw2A, sw4Mid, sw2B, lampStair], stairWires, "Staircase_4Way");
            var (loadedSw4Comps, loadedSw4Wires, _) = CircuitSerializer.DeserializeFromJsonString(sw4Json);
            var restoredSw4 = loadedSw4Comps.OfType<SwitchComponent>().SingleOrDefault(s => s.SwitchKind == SwitchKind.Intermediate_4Way);
            Assert(restoredSw4 is not null && restoredSw4.Position == 1 && restoredSw4.Terminals.Count == 4 && loadedSw4Wires.Count == 7,
                "Suite 13: Lưu/mở JSON cho SWITCH_4WAY phải giữ nguyên Position=1, đủ 4 chân và 7 dây nối.");

            // Kiểm thử MicroSwitchComponent (MICRO_SWITCH: 3 chân C, NO, NC)
            var microReg = ComponentRegistry.Create(MicroSwitchComponent.TypeId) as MicroSwitchComponent;
            Assert(microReg is not null && microReg.Terminals.Count == 3 && microReg.ActionMode == PushButtonActionMode.Momentary,
                "Suite 13: MICRO_SWITCH phải có đúng 3 chân (C, NO, NC) và mặc định chế độ Momentary.");

            var dcMicro = new DcSourceComponent { DisplayName = "DC_MS" };
            var lampNc = new PilotLightComponent(PilotLightColor.Red) { DisplayName = "H_NC", VoltageRating = CoilVoltageRating.DC_24V };
            var lampNo = new PilotLightComponent(PilotLightColor.Green) { DisplayName = "H_NO", VoltageRating = CoilVoltageRating.DC_24V };
            List<WireModel> microWires =
            [
                new(dcMicro.PlusTerminal, microReg!.PinCom, WireColorPreset.Red_L1_DCPlus),
                new(microReg.PinNc, lampNc.X1, WireColorPreset.Yellow_L2),
                new(microReg.PinNo, lampNo.X1, WireColorPreset.Blue_L3),
                new(dcMicro.MinusTerminal, lampNc.X2, WireColorPreset.Black_N_DCMinus),
                new(dcMicro.MinusTerminal, lampNo.X2, WireColorPreset.Black_N_DCMinus)
            ];
            engine.BindCircuit([dcMicro, microReg, lampNc, lampNo], microWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(lampNc.IsLit && !lampNo.IsLit, "Suite 13: Micro Switch chưa tác động phải thông C-NC và hở C-NO.");
            microReg.IsActuated = true;
            engine.StepSimulation(0.05);
            Assert(!lampNc.IsLit && lampNo.IsLit, "Suite 13: Micro Switch khi tác động phải thông C-NO và ngắt C-NC.");
            engine.Stop();

            microReg.ActionMode = PushButtonActionMode.Latching;
            microReg.IsActuated = true;
            string microJson = CircuitSerializer.SerializeToJsonString([dcMicro, microReg, lampNc, lampNo], microWires, "MicroSwitch_Verify");
            var (loadedMsComps, loadedMsWires, _) = CircuitSerializer.DeserializeFromJsonString(microJson);
            var restoredMs = loadedMsComps.OfType<MicroSwitchComponent>().SingleOrDefault();
            Assert(restoredMs is not null && restoredMs.ActionMode == PushButtonActionMode.Latching && restoredMs.IsActuated && loadedMsWires.Count == 5,
                "Suite 13: Lưu/mở JSON cho MICRO_SWITCH phải giữ nguyên ActionMode=Latching, IsActuated=true và đủ 5 dây nối.");

            // Kiểm thử ME-8104 LimitSwitchComponent dạng dọc (100x140) có 4 chân 1, 2, 3, 4 thẳng hàng đáy cách đều 20px
            var lsCheck = new LimitSwitchComponent { DisplayName = "SQ_CHECK" };
            Assert(lsCheck.Width == 100 && lsCheck.Height == 140 && lsCheck.Terminals.Count == 4,
                "Suite 13: ME-8104 phải có kích thước 100x140 và đúng 4 chân đấu nối.");
            Assert(lsCheck.Terminals.All(t => t.Side == TerminalSide.Bottom && t.RelY == 140),
                "Suite 13: Toàn bộ 4 chân của ME-8104 phải nằm ở hàng đáy (TerminalSide.Bottom, RelY=140).");
            Assert(lsCheck.Nc1.RelX == 20 && lsCheck.Nc2.RelX == 40 && lsCheck.No3.RelX == 60 && lsCheck.No4.RelX == 80,
                "Suite 13: 4 chân đáy của ME-8104 phải xếp thẳng hàng cách đều 20px theo thứ tự 1(20), 2(40), 3(60), 4(80).");
            Assert(lsCheck.GetInternalConductivePaths().Any(p => p.TerminalA == lsCheck.Nc1 && p.TerminalB == lsCheck.Nc2),
                "Suite 13: ME-8104 ở trạng thái chờ phải thông mạch NC (1-2).");
            lsCheck.IsActuated = true;
            Assert(lsCheck.GetInternalConductivePaths().Any(p => p.TerminalA == lsCheck.No3 && p.TerminalB == lsCheck.No4),
                "Suite 13: ME-8104 ở trạng thái tác động phải thông mạch NO (3-4).");

            // 14. Kiểm thử toàn diện Mạch nguyên lý IEC 60617, đồng bộ 2 chiều, JSON & WiringNetlistChecker
            LocalizationManager.SetLanguage("vi");
            string[] nonPlcPresetKeys = ["PRESET_LAMP", "PRESET_DOL", "PRESET_STAR_DELTA", "PRESET_2WIRE_AC_RELAY"];
            foreach (string key in nonPlcPresetKeys)
            {
                var def = PresetCircuitFactory.Presets.Single(p => p.Key == key);
                var (pComps, pWires, pSyms, pSchWires) = def.BuildWithSchematic();
                Assert(pSyms.Count >= 4 && pSchWires.Count >= 4,
                    $"Suite 14 ({key}): Mạch mẫu phải có sẵn sơ đồ nguyên lý IEC đầy đủ.");

                var checkOk = WiringNetlistChecker.Check(pSyms, pSchWires, pComps, pWires);
                Assert(checkOk.IsPassed,
                    $"Suite 14 ({key}): Mạch mẫu chuẩn phải đạt 100% Netlist Check, nhưng báo: {checkOk.SummaryText} | {string.Join("; ", checkOk.Issues.Select(i => i.Description))}");
            }

            // Xác nhận tách biệt hoàn toàn khỏi PLC
            var plcDummy = new PlcControllerComponent { DisplayName = "PLC_EXCL" };
            foreach (SchematicSymbolType st in Enum.GetValues<SchematicSymbolType>())
            {
                Assert(SchematicComponentLinkHelper.GetPinMappingPresets(st, plcDummy).Count == 0,
                    $"Suite 14: Ký hiệu nguyên lý {st} KHÔNG được phép liên kết vào PLC!");
            }

            // Kiểm thử đồng bộ 2 chiều + JSON Round-trip + Tương thích ngược JSON cũ (không có Schematic) trên PRESET_DOL
            var dolDef = PresetCircuitFactory.Presets.Single(p => p.Key == "PRESET_DOL");
            var (dolComps, dolWires, dolSyms, dolSchWires) = dolDef.BuildWithSchematic();

            string dolJsonWithSch = CircuitSerializer.SerializeToJsonString(dolComps, dolWires, "DOL_Sch", indented: false, dolSyms, dolSchWires);
            var (rtSchComps, rtSchWires, rtSyms, rtSchLines, _) = CircuitSerializer.DeserializeFullFromJsonString(dolJsonWithSch);
            Assert(rtSyms.Count == dolSyms.Count && rtSchLines.Count == dolSchWires.Count,
                "Suite 14: Lưu/mở JSON có SchematicSymbols & SchematicWires phải giữ nguyên 100% số ký hiệu & dây.");
            Assert(WiringNetlistChecker.Check(rtSyms, rtSchLines, rtSchComps, rtSchWires).IsPassed,
                "Suite 14: Sau khi nạp lại từ JSON, DOL phải vẫn đạt 100% Netlist Check.");

            string legacyJsonNoSch = CircuitSerializer.SerializeToJsonString(dolComps, dolWires, "Legacy_NoSch");
            var (legComps, legWires, legSyms, legSchWires, _) = CircuitSerializer.DeserializeFullFromJsonString(legacyJsonNoSch);
            Assert(legComps.Count == dolComps.Count && legWires.Count == dolWires.Count && legSyms.Count == 0 && legSchWires.Count == 0,
                "Suite 14: File JSON cũ không chứa SchematicSymbols/SchematicWires phải nạp bình thường không lỗi.");

            // Đồng bộ mô phỏng 2 chiều trên DOL: nhấn nút START -> cuộn hút KM1 có điện & tiếp điểm động lực đóng
            var dolStart = dolComps.OfType<PushButtonComponent>().Single(b => b.DisplayName == "START");
            var dolKm = dolComps.OfType<ContactorComponent>().Single(c => c.DisplayName == "KM1");
            var symKmCoil = dolSyms.Single(s => s.SymbolType == SchematicSymbolType.ContactorCoil);
            var symKmPow = dolSyms.Single(s => s.SymbolType == SchematicSymbolType.PowerContact3P);

            engine.BindCircuit(dolComps, dolWires);
            engine.Start();
            engine.StepSimulation(0.05);
            Assert(!SchematicComponentLinkHelper.IsCoilOrLoadActive(symKmCoil, dolKm) && !SchematicComponentLinkHelper.IsContactClosed(symKmPow, dolKm),
                "Suite 14: Trước khi nhấn START, cuộn hút KM1 và tiếp điểm động lực trên nguyên lý phải ở trạng thái nhả.");
            dolStart.IsPressed = true;
            engine.StepSimulation(0.05);
            dolStart.IsPressed = false;
            engine.StepSimulation(0.05);
            Assert(SchematicComponentLinkHelper.IsCoilOrLoadActive(symKmCoil, dolKm) && SchematicComponentLinkHelper.IsContactClosed(symKmPow, dolKm),
                "Suite 14: Sau khi nhấn START, cuộn hút KM1 phải tô sáng và tiếp điểm động lực tự giữ đóng trên sơ đồ nguyên lý.");
            var liveWireStates = SchematicRenderer.EvaluateWireStates(dolSchWires, dolComps, isSimulating: true);
            Assert(liveWireStates.Values.Any(v => v.IsEnergized),
                "Suite 14: Dây nguyên lý phải tự động cập nhật trạng thái mang điện (IsEnergized) từ thiết bị gốc.");
            engine.Stop();

            // Kiểm thử Netlist Checker phát hiện Thiếu dây, Đấu thừa/Sai dây & Ký hiệu chưa liên kết
            var badWires = dolWires.ToList();
            // Tháo dây tự giữ STOP(12) <-> KM1(13)
            var removed = badWires.RemoveAll(w =>
                (w.TerminalA.Owner.DisplayName == "STOP" && w.TerminalB.Owner.DisplayName == "KM1" && w.TerminalB.Id == "13") ||
                (w.TerminalB.Owner.DisplayName == "STOP" && w.TerminalA.Owner.DisplayName == "KM1" && w.TerminalA.Id == "13"));
            Assert(removed == 1, "Suite 14: Phải tháo đúng 1 dây tự giữ mẫu.");
            // Đấu sai thêm 1 dây nối KM1(14) <-> H2(X1)
            var dolLampTrip = dolComps.OfType<PilotLightComponent>().Single(p => p.DisplayName.Contains("TRIP"));
            badWires.Add(new WireModel(dolKm.No14!, dolLampTrip.X1, WireColorPreset.Red_L1_DCPlus));
            // Thêm 1 ký hiệu chưa liên kết
            var badSyms = dolSyms.ToList();
            badSyms.Add(SchematicSymbolFactory.Create(SchematicSymbolType.AuxContactNO, 760, 200));

            var faultCheck = WiringNetlistChecker.Check(badSyms, dolSchWires, dolComps, badWires);
            Assert(!faultCheck.IsPassed, "Suite 14: Netlist Checker phải báo lỗi khi có dây thiếu, dây sai và ký hiệu chưa liên kết.");
            Assert(faultCheck.Issues.Any(i => i.Kind == NetlistIssueKind.MissingConnection),
                "Suite 14: Netlist Checker phải phát hiện đúng lỗi THIẾU DÂY (MissingConnection).");
            Assert(faultCheck.Issues.Any(i => i.Kind == NetlistIssueKind.ExtraConnection),
                "Suite 14: Netlist Checker phải phát hiện đúng lỗi ĐẤU THỪA / SAI DÂY (ExtraConnection).");
            Assert(faultCheck.Issues.Any(i => i.Kind == NetlistIssueKind.UnlinkedSymbol),
                "Suite 14: Netlist Checker phải phát hiện đúng lỗi KÝ HIỆU CHƯA LIÊN KẾT (UnlinkedSymbol).");

            // 15. Kiểm thử hồi quy toàn bộ 7 mạch mẫu, render đồ họa v1.4.0, biên dịch PLC & Cửa sổ Mạch nguyên lý
            Assert(PresetCircuitFactory.Presets.Count == 7,
                $"Suite 15: Phải có đủ 7 mạch mẫu chuẩn (thực tế: {PresetCircuitFactory.Presets.Count}).");
            foreach (var preset in PresetCircuitFactory.Presets)
            {
                var (comps, wires, syms, schWires) = preset.BuildWithSchematic();
                Assert(comps.Count > 0 && wires.Count > 0, $"Suite 15 ({preset.Key}): Mạch mẫu không được rỗng.");

                WireRouter.RouteAllWires(wires, comps);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    var zones = new List<ComponentHitZone>();
                    foreach (var comp in comps)
                        ComponentRenderer.DrawComponent(dc, comp, false, false, null, null, false, 1.0, zones);
                }

                foreach (var plc in comps.OfType<PlcControllerComponent>())
                {
                    var res = PlcProgramCompiler.Compile(plc.DraftProgram);
                    Assert(res.Success && res.ErrorCount == 0,
                        $"Suite 15 ({preset.Key}): Chương trình PLC phải biên dịch 0 lỗi (Errors={res.ErrorCount}).");
                }

                engine.BindCircuit(comps, wires);
                engine.Start();
                engine.StepSimulation(0.05);
                Assert(engine.ActiveFault is null,
                    $"Suite 15 ({preset.Key}): Mạch mẫu khi chạy mô phỏng bước đầu không được phát sinh sự cố ({engine.ActiveFault?.Title}).");
                engine.Stop();
            }

            var schDoc = new SchematicDocument();
            schDoc.ReplaceAll(dolSyms, dolSchWires);
            var schWin = new WiringSim.UI.Dialogs.SchematicWindow();
            schWin.BindProject(schDoc, () => dolComps, () => dolWires, AppMode.Design);
            WireRouter.RouteAllSchematicWires(schDoc.Wires, schDoc.Symbols);
            var schDv = new DrawingVisual();
            using (var sdc = schDv.RenderOpen())
            {
                var schTopo = WireRouter.AnalyzeSchematicTopology(schDoc.Wires, schDoc.Symbols);
                SchematicRenderer.DrawSchematicWires(
                    sdc, schDoc.Wires, schDoc.Symbols, dolComps, schTopo,
                    selectedWire: null, hoveredWire: null, isSimulating: false, ThemeManager.CanvasColors);
                foreach (var sym in schDoc.Symbols)
                {
                    var linked = dolComps.FirstOrDefault(c => c.Id == sym.LinkedComponentId);
                    SchematicRenderer.DrawSymbol(
                        sdc, sym, linked, ThemeManager.CanvasColors,
                        false, false, false, false, false, null, null, 1.0);
                }
            }
            schWin.ForceClose();

            Console.WriteLine("SELF_VERIFY_PASSED: All v1.4.1_Release suites passed!");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"SELF_VERIFY_FAILED: {ex}");
            return 1;
        }
    }

    private static void Assert(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
