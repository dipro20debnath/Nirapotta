using System.Globalization;
using System.Windows;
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
        Loaded += async (_, _) => await RefreshServiceStatusAsync();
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
            var checks = await _service.TryGetSecurityChecksAsync(CancellationToken.None);
            if (checks is null)
            {
                ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Scan_Failed");
                return;
            }
            var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            Results.ItemsSource = checks.Select(c => CheckPresenter.Present(c, FindResource, culture)).ToList();
            NotScannedCard.Visibility = Visibility.Collapsed;
            ScanMessage.Visibility = Visibility.Collapsed;
            ScanButton.SetResourceReference(ContentProperty, "Scan_Again");
            await RefreshServiceStatusAsync();
        }
        finally
        {
            ScanButton.IsEnabled = true;
        }
    }

    private void OnReviewConsent(object sender, RoutedEventArgs e) =>
        App.SwitchWindow(this, new OnboardingWindow(startStep: 2));
}
