using System.Globalization;
using Nirapotta.Core.Ipc;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nirapotta.App;

public partial class MainWindow : FluentWindow
{
    private static readonly CultureInfo Bangla = CultureInfo.GetCultureInfo("bn-BD");
    private readonly ServiceClient _service = new(ServerVerifier.IsGenuineService);

    public MainWindow()
    {
        InitializeComponent();
        SystemThemeWatcher.Watch(this);
        Loaded += async (_, _) => await RefreshServiceStatusAsync();
    }

    private async Task RefreshServiceStatusAsync()
    {
        var status = await _service.TryGetStatusAsync(CancellationToken.None);
        ServiceStatusText.Text = status is null
            ? "পর্যবেক্ষণ সার্ভিস চলছে না। Nirapotta আবার ইনস্টল করুন বা কম্পিউটার রিস্টার্ট দিন।"
            : $"পর্যবেক্ষণ সার্ভিস চলছে · সংস্করণ {status.ServiceVersion} · {status.EventCount.ToString(Bangla)}টি ইভেন্ট রেকর্ড হয়েছে";
    }
}
