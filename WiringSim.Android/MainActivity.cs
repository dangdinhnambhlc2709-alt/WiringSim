using Android.App;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using AndroidX.Core.View;
using Avalonia;
using Avalonia.Android;
using WiringSim.Avalonia.Services;
using WiringSim.Core.Services;

namespace WiringSim.Android;

[Activity(
    Label = "WiringSim",
    Theme = "@style/WiringSimTheme",
    Icon = "@drawable/ic_launcher",
    MainLauncher = true,
    ScreenOrientation = ScreenOrientation.SensorLandscape,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
public class MainActivity : AvaloniaMainActivity<WiringSim.Avalonia.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder)
    {
        return base.CustomizeAppBuilder(builder);
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        SyncAndroidAppVersion();
        base.OnCreate(savedInstanceState);
        ConfigureImmersiveLandscape();
        AttachSafeAreaInsetsListener();
    }

    private void SyncAndroidAppVersion()
    {
        try
        {
            if (PackageManager is null || string.IsNullOrWhiteSpace(PackageName)) return;
            PackageInfo? info = OperatingSystem.IsAndroidVersionAtLeast(33)
                ? PackageManager.GetPackageInfo(PackageName, PackageManager.PackageInfoFlags.Of(0L))
                : PackageManager.GetPackageInfo(PackageName, 0);
            if (!string.IsNullOrWhiteSpace(info?.VersionName))
                GitHubUpdateService.OverrideCurrentVersion = info.VersionName;
        }
        catch
        {
            GitHubUpdateService.OverrideCurrentVersion ??= "1.4.0";
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            ConfigureImmersiveLandscape();
            Window?.DecorView.RequestApplyInsets();
        }
    }

    private void ConfigureImmersiveLandscape()
    {
        if (Window is null) return;

        Window.AddFlags(WindowManagerFlags.KeepScreenOn);
        WindowCompat.SetDecorFitsSystemWindows(Window, false);

        var controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
        if (controller is not null)
        {
            controller.SystemBarsBehavior = WindowInsetsControllerCompat.BehaviorShowTransientBarsBySwipe;
            controller.Hide(WindowInsetsCompat.Type.SystemBars());
        }
    }

    private void AttachSafeAreaInsetsListener()
    {
        if (Window?.DecorView is null) return;
        ViewCompat.SetOnApplyWindowInsetsListener(Window.DecorView, new SafeAreaInsetsListener(this));
        ViewCompat.RequestApplyInsets(Window.DecorView);
    }

    private sealed class SafeAreaInsetsListener(Activity activity) : Java.Lang.Object, IOnApplyWindowInsetsListener
    {
        public WindowInsetsCompat OnApplyWindowInsets(global::Android.Views.View v, WindowInsetsCompat insets)
        {
            var cutout = insets.GetInsets(WindowInsetsCompat.Type.DisplayCutout());
            var sysBars = insets.GetInsets(WindowInsetsCompat.Type.SystemBars());

            float density = activity.Resources?.DisplayMetrics?.Density ?? 1f;
            if (density <= 0.1f) density = 1f;

            // Ưu tiên tránh camera nốt ruồi (DisplayCutout); khi thanh hệ thống đang hiện cũng tính thêm an toàn
            double leftDp = Math.Max(cutout?.Left ?? 0, sysBars?.Left ?? 0) / density;
            double topDp = (cutout?.Top ?? 0) / density;
            double rightDp = Math.Max(cutout?.Right ?? 0, sysBars?.Right ?? 0) / density;
            double bottomDp = (cutout?.Bottom ?? 0) / density;

            SafeAreaService.UpdateInsets(leftDp, topDp, rightDp, bottomDp);

            return ViewCompat.OnApplyWindowInsets(v, insets) ?? insets;
        }
    }
}
