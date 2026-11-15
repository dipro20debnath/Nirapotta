using System.Windows;
using Wpf.Ui.Appearance;

namespace Nirapotta.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        ApplicationThemeManager.Changed += (theme, _) => ApplyTokens(theme);
        ApplicationThemeManager.ApplySystemTheme();
        ApplyTokens(ApplicationThemeManager.GetAppTheme());
    }

    /// <summary>Swaps the generated token dictionary so DynamicResource brushes follow the theme.</summary>
    private void ApplyTokens(ApplicationTheme theme)
    {
        var name = theme == ApplicationTheme.Dark ? "Dark" : "Light";
        var dictionaries = Resources.MergedDictionaries;
        var current = dictionaries.FirstOrDefault(d => d.Source?.OriginalString.Contains("Themes/Tokens.", StringComparison.Ordinal) == true);
        var next = new ResourceDictionary { Source = new Uri($"Themes/Tokens.{name}.xaml", UriKind.Relative) };
        if (current is not null)
        {
            dictionaries[dictionaries.IndexOf(current)] = next;
        }
        else
        {
            dictionaries.Add(next);
        }
    }
}
