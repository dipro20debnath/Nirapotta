using System.Windows;
using Nirapotta.Core.Settings;
using Wpf.Ui.Appearance;

namespace Nirapotta.App;

public partial class App : Application
{
    public UserSettings Settings { get; private set; } = new();

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeManager.Changed += (theme, _) => SwapDictionary("Themes/Tokens.", theme == ApplicationTheme.Dark ? "Dark" : "Light");
        ApplicationThemeManager.ApplySystemTheme();
        SwapDictionary("Themes/Tokens.", ApplicationThemeManager.GetAppTheme() == ApplicationTheme.Dark ? "Dark" : "Light");

        Settings = SettingsStore.Load(SettingsStore.DefaultPath);
        ApplyPreferences(Settings);

        Window first = Settings.NeedsOnboarding ? new OnboardingWindow() : new MainWindow();
        first.Show();
    }

    /// <summary>Saves the settings and applies language and simple mode immediately.</summary>
    public void UpdateSettings(UserSettings settings)
    {
        Settings = settings;
        SettingsStore.Save(SettingsStore.DefaultPath, settings);
        ApplyPreferences(settings);
    }

    public void ApplyPreferences(UserSettings settings)
    {
        SwapDictionary("Themes/Strings.", settings.Language == UserSettings.English ? "en" : "bn");
        Resources["BaseFontSize"] = settings.SimpleMode ? 17d : 14d;
    }

    /// <summary>Shows <paramref name="next"/> before closing <paramref name="current"/>, so the app (OnLastWindowClose) keeps running.</summary>
    public static void SwitchWindow(Window current, Window next)
    {
        next.Show();
        current.Close();
    }

    private void SwapDictionary(string prefix, string variant)
    {
        var dictionaries = Resources.MergedDictionaries;
        var next = new ResourceDictionary { Source = new Uri($"{prefix}{variant}.xaml", UriKind.Relative) };
        var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.StartsWith(prefix, StringComparison.Ordinal) == true);
        if (current is null)
        {
            dictionaries.Add(next);
        }
        else if (current.Source!.OriginalString != next.Source.OriginalString)
        {
            dictionaries[dictionaries.IndexOf(current)] = next;
        }
    }
}
