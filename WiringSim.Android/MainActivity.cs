using Android.App;
using Android.Content.PM;
using Android.Content.Res;
using Android.Graphics.Drawables;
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
        return base.CustomizeAppBuilder(builder)
            .With(new AndroidPlatformOptions
            {
                RenderingMode = new[]
                {
                    AndroidRenderingMode.Egl,
                    AndroidRenderingMode.Vulkan,
                    AndroidRenderingMode.Software
                }
            });
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        SyncAndroidAppVersion();
        ThemeManager.SystemDarkThemeResolver = IsAndroidNightModeActive;

        // Cold-start theme sync BEFORE base.OnCreate (DEV-16, BH-02)
        var settingsResult = AppSettingsService.LoadAndMigrate();
        int initialThemePref = AppSettingsService.GetThemePreference(
            settingsResult.Settings,
            defaultCode: AppSettingsService.DefaultThemePreference);
        ApplyAndroidWindowTheme(ResolveEffectiveDark(initialThemePref));

        base.OnCreate(savedInstanceState);
        ConfigureImmersiveLandscape();
        ApplyAndroidWindowTheme(ThemeManager.IsEffectiveDark);
        RequestHighRefreshRate();
        AttachSafeAreaInsetsListener();

        ThemeManager.ThemeChanged -= OnAvaloniaThemeChanged;
        ThemeManager.ThemeChanged += OnAvaloniaThemeChanged;
    }

    protected override void OnDestroy()
    {
        ThemeManager.ThemeChanged -= OnAvaloniaThemeChanged;
        if (ThemeManager.SystemDarkThemeResolver == IsAndroidNightModeActive)
        {
            ThemeManager.SystemDarkThemeResolver = null;
        }
        base.OnDestroy();
    }

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        base.OnConfigurationChanged(newConfig);
        if (ThemeManager.CurrentPreference == AppSettingsService.ThemeSystem)
        {
            ThemeManager.ApplyTheme(AppSettingsService.ThemeSystem, persist: false);
            ApplyAndroidWindowTheme(ThemeManager.IsEffectiveDark);
        }
    }

    private void OnAvaloniaThemeChanged()
    {
        RunOnUiThread(() => ApplyAndroidWindowTheme(ThemeManager.IsEffectiveDark));
    }

    private bool IsAndroidNightModeActive()
    {
        UiMode nightMask = (Resources?.Configuration?.UiMode ?? UiMode.NightUndefined) & UiMode.NightMask;
        return nightMask == UiMode.NightYes;
    }

    private bool ResolveEffectiveDark(int themePreference) => themePreference switch
    {
        AppSettingsService.ThemeDark => true,
        AppSettingsService.ThemeLight => false,
        _ => IsAndroidNightModeActive()
    };

    private void ApplyAndroidWindowTheme(bool isDark)
    {
        try
        {
            if (Window is null) return;
            string bgHex = isDark
                ? ThemeTokenCatalog.DarkChromeTokens["AppBgBrush"]
                : ThemeTokenCatalog.LightChromeTokens["AppBgBrush"];
            Window.SetBackgroundDrawable(new ColorDrawable(global::Android.Graphics.Color.ParseColor(bgHex)));

            if (Window.DecorView is not null)
            {
                var controller = WindowCompat.GetInsetsController(Window, Window.DecorView);
                if (controller is not null)
                {
                    controller.AppearanceLightStatusBars = !isDark;
                    controller.AppearanceLightNavigationBars = !isDark;
                }
            }
        }
        catch
        {
        }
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
            GitHubUpdateService.OverrideCurrentVersion ??= "1.0.0";
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            ConfigureImmersiveLandscape();
            ApplyAndroidWindowTheme(ThemeManager.IsEffectiveDark);
            RequestHighRefreshRate();
            Window?.DecorView.RequestApplyInsets();
        }
    }

    private void RequestHighRefreshRate()
    {
        try
        {
            if (Window is null) return;
            var attrs = Window.Attributes;
            if (attrs is null) return;

            float targetRate = 120f;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                Display? display = Display;
                if (display is not null)
                {
                    var modes = display.GetSupportedModes();
                    var current = display.GetMode();
                    int curW = current?.PhysicalWidth ?? 0;
                    int curH = current?.PhysicalHeight ?? 0;
                    float bestRate = current?.RefreshRate ?? 60f;
                    Display.Mode? bestMode = null;

                    if (modes is not null)
                    {
                        foreach (var mode in modes)
                        {
                            if (curW > 0 && curH > 0 &&
                                (mode.PhysicalWidth != curW || mode.PhysicalHeight != curH))
                                continue;

                            if (mode.RefreshRate > bestRate)
                            {
                                bestRate = mode.RefreshRate;
                                bestMode = mode;
                            }
                        }
                    }

                    if (bestMode is not null)
                    {
                        attrs.PreferredDisplayModeId = bestMode.ModeId;
                        targetRate = bestMode.RefreshRate;
                    }
                    else if (current is not null)
                    {
                        targetRate = bestRate;
                    }
                }
            }

            attrs.PreferredRefreshRate = targetRate;
            Window.Attributes = attrs;

            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                TrySetSurfaceFrameRateRecursive(Window.DecorView, targetRate);
            }
        }
        catch
        {
            // Bỏ qua an toàn nếu thiết bị hoặc ROM hạn chế thay đổi tần số quét
        }
    }

    private static void TrySetSurfaceFrameRateRecursive(global::Android.Views.View? root, float frameRate)
    {
        if (root is null || !OperatingSystem.IsAndroidVersionAtLeast(30))
            return;

        if (root is SurfaceView sv && sv.Holder?.Surface is { IsValid: true } surface)
        {
            try
            {
                // FRAME_RATE_COMPATIBILITY_DEFAULT = 0
                surface.SetFrameRate(frameRate, 0);
            }
            catch
            {
            }
        }

        if (root is ViewGroup vg)
        {
            for (int i = 0; i < vg.ChildCount; i++)
                TrySetSurfaceFrameRateRecursive(vg.GetChildAt(i), frameRate);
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
