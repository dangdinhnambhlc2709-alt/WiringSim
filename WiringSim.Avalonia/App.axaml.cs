using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using WiringSim.Avalonia.Services;
using WiringSim.Avalonia.Views;
using WiringSim.Core.Services;

namespace WiringSim.Avalonia;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        var settingsResult = AppSettingsService.LoadAndMigrate();
        LocalizationManager.SetLanguage(settingsResult.Settings.Language);
        int themePreference = AppSettingsService.GetThemePreference(
            settingsResult.Settings,
            defaultCode: AppSettingsService.DefaultThemePreference);
        ThemeManager.ApplyTheme(themePreference, persist: false);

        if (PlatformSettings is not null)
        {
            PlatformSettings.ColorValuesChanged += (_, _) =>
            {
                if (ThemeManager.CurrentPreference == AppSettingsService.ThemeSystem)
                {
                    ThemeManager.ApplyTheme(AppSettingsService.ThemeSystem, persist: false);
                }
            };
        }

        if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
        {
            singleView.MainView = new MainView(settingsResult.MigratedToEnglishDefault);
        }
        else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.MainWindow = new Window
            {
                Title = "WiringSim",
                Width = 1180,
                Height = 680,
                Content = new MainView(settingsResult.MigratedToEnglishDefault)
            };
        }

        base.OnFrameworkInitializationCompleted();
    }
}
