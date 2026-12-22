using System.Windows;
using Nirapotta.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nirapotta.App;

/// <summary>First-run flow: welcome → language and simple mode → what we check and consent.</summary>
public partial class OnboardingWindow : FluentWindow
{
    private int _step;
    private UserSettings _draft;

    public OnboardingWindow(int startStep = 0)
    {
        InitializeComponent();
        Loaded += (_, _) => WindowA11y.NameTitleBarButtons(this);
        SystemThemeWatcher.Watch(this);
        _draft = App.Current.Settings;
        LangBangla.IsChecked = _draft.Language != UserSettings.English;
        LangEnglish.IsChecked = _draft.Language == UserSettings.English;
        SimpleMode.IsChecked = _draft.SimpleMode;
        ShowStep(startStep);
        Loaded += (_, _) =>
        {
            if (_step == 0)
            {
                Motion.Welcome(LogoLeftHand, LogoRightHand, LogoLamp);
            }
        };
    }

    private void ShowStep(int step)
    {
        _step = step;
        StepWelcome.Visibility = step == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepLanguage.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepConsent.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        NavButtons.Visibility = step < 2 ? Visibility.Visible : Visibility.Collapsed;
        ConsentButtons.Visibility = step == 2 ? Visibility.Visible : Visibility.Collapsed;
        BackButton.Visibility = step == 1 ? Visibility.Visible : Visibility.Collapsed;
        NextButton.SetResourceReference(ContentProperty, step == 0 ? "Onb_Start" : "Onb_Next");
        if (IsLoaded)
        {
            Motion.Reveal(step switch { 0 => StepWelcome, 1 => StepLanguage, _ => StepConsent });
        }
    }

    private void OnNext(object sender, RoutedEventArgs e) => ShowStep(_step + 1);

    private void OnBack(object sender, RoutedEventArgs e) => ShowStep(Math.Max(0, _step - 1));

    private void OnLanguageChanged(object sender, RoutedEventArgs e)
    {
        _draft = _draft with { Language = LangEnglish.IsChecked == true ? UserSettings.English : UserSettings.Bangla };
        App.Current.ApplyPreferences(_draft); // preview the language right away
    }

    private void OnSimpleModeChanged(object sender, RoutedEventArgs e)
    {
        _draft = _draft with { SimpleMode = SimpleMode.IsChecked == true };
        App.Current.ApplyPreferences(_draft);
    }

    private void OnAgree(object sender, RoutedEventArgs e) => Finish(granted: true);

    private void OnDecline(object sender, RoutedEventArgs e) => Finish(granted: false);

    private void Finish(bool granted)
    {
        var consent = new ConsentRecord(granted, PrivacyPolicy.Version, DateTimeOffset.UtcNow);
        App.Current.UpdateSettings(_draft with { OnboardingDone = true, Consent = consent });
        App.SwitchWindow(this, new MainWindow());
    }

    private void OnPrivacyPolicy(object sender, RoutedEventArgs e) => App.OpenPrivacyPolicy();
}
