using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Notifications;
using Nirapotta.Core.Settings;
using Forms = System.Windows.Forms;

namespace Nirapotta.App;

/// <summary>
/// The notification-area icon. Every few seconds it asks the service for its status (one small
/// message); when a newer alert exists (or once a minute) it fetches the alerts and shows the
/// new high and critical ones as Windows notifications (a balloon from a tray icon is shown
/// as a toast on Windows 10 and 11), following <see cref="AlertThrottle"/>. Medium and low
/// alerts stay in the app. Polls only while the user's consent is valid.
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1863", Justification = "Format strings come from the language dictionary and change when the language does; toasts are rare.")]
internal sealed partial class TrayHost : IDisposable
{
    // Real-time watch: an alert reaches the user within these seconds (LivePoll).
    private static readonly TimeSpan PollInterval = Nirapotta.Core.Watch.LivePoll.Interval;

    private readonly Forms.NotifyIcon _icon = new();
    private readonly ServiceClient _service = new(ServerVerifier.IsGenuineService);
    private readonly AlertThrottle _throttle = new();
    private readonly DispatcherTimer _timer;
    private readonly Action _showMain;
    private readonly Icon _calm;
    private readonly Icon _alert;
    private TrayState _state;
    private bool _polling;
    private long? _fetchedUpTo;
    private DateTimeOffset? _lastFetch;
    private int _serious;

    public TrayHost(Action showMain, Action exit)
    {
        _showMain = showMain;
        _state = TrayStateStore.Load(TrayStateStore.DefaultPath);
        _calm = MakeIcon(attention: false);
        _alert = MakeIcon(attention: true);
        _icon.Icon = _calm;
        _icon.Text = S("Tray_Tooltip");
        _icon.DoubleClick += (_, _) => showMain();
        _icon.BalloonTipClicked += (_, _) => showMain();
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add(S("Tray_Open"), null, (_, _) => showMain());
        menu.Items.Add(S("Tray_Exit"), null, (_, _) => exit());
        _icon.ContextMenuStrip = menu;
        _icon.Visible = true;
        _timer = new DispatcherTimer { Interval = PollInterval };
        _timer.Tick += async (_, _) => await PollAsync();
        _timer.Start();
        // First look soon after start-up (e.g. failed logons while the user was away).
        _ = Task.Delay(TimeSpan.FromSeconds(10)).ContinueWith(_ => App.Current.Dispatcher.InvokeAsync(PollAsync), TaskScheduler.Default);
    }

    private static string S(string key) => App.Current.TryFindResource(key) as string ?? key;

    private static CultureInfo Culture =>
        App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");

    /// <summary>Once, the first time the main window is closed: "still running here".</summary>
    public void ShowHintOnce()
    {
        if (_state.HintShown)
        {
            return;
        }
        _icon.ShowBalloonTip(10_000, S("Tray_Hint_Title"), S("Tray_Hint"), Forms.ToolTipIcon.Info);
        Save(_state with { HintShown = true });
    }

    private async Task PollAsync()
    {
        if (_polling || !App.Current.Settings.MayScan)
        {
            return;
        }
        _polling = true;
        try
        {
            var status = await _service.TryGetStatusAsync(CancellationToken.None);
            if (status is null)
            {
                return;
            }
            var now = DateTimeOffset.UtcNow;
            if (!Nirapotta.Core.Watch.LivePoll.ShouldFetchAlerts(status.LastAlertId, _fetchedUpTo, _lastFetch, now))
            {
                ShowState(status);
                return;
            }
            var alerts = await _service.TryGetAlertsAsync(CancellationToken.None);
            if (alerts is null)
            {
                return;
            }
            _fetchedUpTo = status.LastAlertId;
            _lastFetch = now;
            _serious = alerts.Count(a => NotificationPolicy.For(a.Severity) != Delivery.InApp && now - a.Time < TimeSpan.FromHours(24));
            ShowState(status);

            var maxId = alerts.Count == 0 ? 0 : alerts.Max(a => a.Id);
            if (_state.LastAlertId is not { } last)
            {
                // First run: what happened before the tray existed is in the app, not in toasts.
                Save(_state with { LastAlertId = maxId });
                return;
            }
            var fresh = alerts.Where(a => a.Id > last).ToList();
            if (fresh.Count == 0)
            {
                return;
            }
            Save(_state with { LastAlertId = Math.Max(last, maxId) });
            Toast(_throttle.Decide(fresh, now));
        }
        finally
        {
            _polling = false;
        }
    }

    /// <summary>The icon gets a dot while there are serious alerts; the tooltip says how many, or the live score.</summary>
    private void ShowState(ServiceStatus status)
    {
        _icon.Icon = _serious > 0 ? _alert : _calm;
        _icon.Text = Clip(_serious > 0
            ? string.Format(Culture, S("Tray_TooltipAlerts"), _serious)
            : status.LiveScore is { } score ? string.Format(Culture, S("Tray_TooltipScore"), score) : S("Tray_Tooltip"));
    }

    private void Toast(ThrottleResult result)
    {
        if (result.Show.Count == 0)
        {
            return;
        }
        var culture = Culture;
        var views = result.Show.Select(a => CheckPresenter.PresentAlert(a, key => App.Current.TryFindResource(key) ?? key, culture)).ToList();
        var held = result.Held > 0 ? " " + string.Format(culture, S("Toast_Held"), result.Held) : "";
        var critical = result.Show.Any(a => NotificationPolicy.For(a.Severity) == Delivery.Urgent);
        var (title, body) = views.Count == 1
            ? (views[0].Title, views[0].Message + held)
            : (string.Format(culture, S("Toast_Many_Title"), views.Count), string.Join("\n", views.Select(v => "• " + v.Title)) + held);
        _icon.ShowBalloonTip(15_000, Clip(title, 63), Clip(body, 255), critical ? Forms.ToolTipIcon.Error : Forms.ToolTipIcon.Warning);
    }

    /// <summary>Windows limits: tooltip 127, balloon title 63, balloon text 255 characters.</summary>
    private static string Clip(string text, int max = 127) => text.Length <= max ? text : text[..(max - 1)] + "…";

    private void Save(TrayState state)
    {
        _state = state;
        try
        {
            TrayStateStore.Save(TrayStateStore.DefaultPath, state);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not fatal: at worst a toast repeats after a restart.
        }
    }

    /// <summary>A 32×32 shield in the brand colour; with an amber dot when there is something to look at.</summary>
    private static Icon MakeIcon(bool attention)
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var shield = new GraphicsPath();
            shield.AddLines(new PointF[] { new(16, 2), new(28, 7), new(27, 18), new(16, 30), new(5, 18), new(4, 7) });
            shield.CloseFigure();
            using var fill = new SolidBrush(Color.FromArgb(0x0F, 0x76, 0x6E));
            g.FillPath(fill, shield);
            using var pen = new Pen(Color.White, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
            g.DrawLines(pen, new PointF[] { new(10, 16), new(14.5f, 20.5f), new(22, 11) });
            if (attention)
            {
                using var dot = new SolidBrush(Color.FromArgb(0xD9, 0x77, 0x06));
                using var ring = new Pen(Color.White, 2f);
                g.FillEllipse(dot, 18, 18, 13, 13);
                g.DrawEllipse(ring, 18, 18, 13, 13);
            }
        }
        var handle = bmp.GetHicon();
        try
        {
            return (Icon)Icon.FromHandle(handle).Clone();
        }
        finally
        {
            DestroyIcon(handle);
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(IntPtr handle);

    public void Dispose()
    {
        _timer.Stop();
        _icon.Visible = false;
        _icon.Dispose();
        _calm.Dispose();
        _alert.Dispose();
    }
}
