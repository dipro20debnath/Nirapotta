using System.Globalization;
using System.Windows;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Settings;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nirapotta.App;

public partial class MainWindow : FluentWindow
{
    private readonly ServiceClient _service = new(ServerVerifier.IsGenuineService);

    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        var mayScan = App.Current.Settings.MayScan;
        NoConsentPanel.Visibility = mayScan ? Visibility.Collapsed : Visibility.Visible;
        ScanButton.IsEnabled = mayScan;
        Loaded += async (_, _) =>
        {
            await RefreshServiceStatusAsync();
            await RefreshAlertsAsync();
        };
    }

    private async Task RefreshServiceStatusAsync()
    {
        var status = await _service.TryGetStatusAsync(CancellationToken.None);
        if (status is null)
        {
            ServiceStatusText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Home_ServiceDown");
            return;
        }
        var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
        var format = (string)FindResource("Home_ServiceUp");
        ServiceStatusText.Text = string.Format(culture, format, status.ServiceVersion, status.EventCount.ToString("N0", culture));
    }

    private async void OnScan(object sender, RoutedEventArgs e)
    {
        ScanButton.IsEnabled = false;
        ScanMessage.Visibility = Visibility.Visible;
        ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Scan_Running");
        try
        {
            var scan = await _service.TryScanAsync(CancellationToken.None);
            if (scan is null)
            {
                ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Scan_Failed");
                return;
            }
            var settings = App.Current.Settings;
            var culture = settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            ShowScore(scan.Assessment, culture);

            var startup = scan.Assessment.Findings.Where(f => f.CheckId is null).ToList();
            AutorunSummary.Text = string.Format(culture, (string)FindResource(startup.Count == 0 ? "Autoruns_Clean" : "Autoruns_Summary"), scan.Assessment.AutorunCount, startup.Count, scan.Assessment.ProcessCount);
            AutorunSummary.Visibility = Visibility.Visible;
            Findings.ItemsSource = startup.Select(f => CheckPresenter.PresentFinding(f, FindResource, settings.Language)).ToList();

            // Most worrying checks first.
            Results.ItemsSource = scan.Checks
                .OrderBy(c => c.Status switch { CheckStatus.Fail => 0, CheckStatus.Warning => 1, CheckStatus.Unknown => 2, CheckStatus.NotApplicable => 3, _ => 4 })
                .Select(c => CheckPresenter.Present(c, FindResource, culture)).ToList();
            NotScannedCard.Visibility = Visibility.Collapsed;
            ScanMessage.Visibility = Visibility.Collapsed;
            ScanButton.SetResourceReference(ContentProperty, "Scan_Again");
            await RefreshServiceStatusAsync();
            await RefreshAlertsAsync();
        }
        finally
        {
            ScanButton.IsEnabled = true;
        }
    }

    private async Task RefreshAlertsAsync()
    {
        var alerts = await _service.TryGetAlertsAsync(CancellationToken.None);
        if (alerts is null)
        {
            return; // service down; the status line already says so
        }
        var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
        AlertsHeader.Visibility = Visibility.Visible;
        AlertsNone.Visibility = alerts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        Alerts.ItemsSource = alerts.Select(a => CheckPresenter.PresentAlert(a, FindResource, culture)).ToList();
    }

    private void ShowScore(Core.Rules.Assessment a, CultureInfo culture)
    {
        var band = Core.SecurityScore.BandOf(a.Score);
        var brush = (System.Windows.Media.Brush)FindResource($"Band{band}Brush");
        ScoreText.Text = a.Score.ToString(culture);
        ScoreText.Foreground = brush;
        BandText.Text = (string)FindResource($"Band_{band}");
        BandText.Foreground = brush;
        System.Windows.Automation.AutomationProperties.SetName(ScorePanel, string.Format(culture, (string)FindResource("Score_Spoken"), a.Score, BandText.Text));
        ScorePanel.Visibility = Visibility.Visible;
    }

    private void OnReviewConsent(object sender, RoutedEventArgs e) =>
        App.SwitchWindow(this, new OnboardingWindow(startStep: 2));
}
