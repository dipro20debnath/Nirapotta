using System.Globalization;
using System.Windows;
using Nirapotta.Core.Checks;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Settings;
using Nirapotta.Core.Watch;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace Nirapotta.App;

public partial class MainWindow : FluentWindow
{
    private readonly ServiceClient _service = new(ServerVerifier.IsGenuineService);

    public MainWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => WindowA11y.NameTitleBarButtons(this);
        SystemThemeWatcher.Watch(this);
        var mayScan = App.Current.Settings.MayScan;
        NoConsentPanel.Visibility = mayScan ? Visibility.Collapsed : Visibility.Visible;
        ScanButton.IsEnabled = mayScan;
        StateChanged += (_, _) => Breathe(WindowState != WindowState.Minimized);
        // Turning Windows "Animation effects" off (or on) applies at once.
        SystemParameters.StaticPropertyChanged += OnSystemParameterChanged;
        Closed += (_, _) => SystemParameters.StaticPropertyChanged -= OnSystemParameterChanged;
        ShowTip();
        SimpleToggle.IsChecked = App.Current.Settings.SimpleMode;
        StartSensorCard();
        StartDataCard();
        ApplySimpleMode();
        _liveTimer = new System.Windows.Threading.DispatcherTimer { Interval = LivePoll.Interval };
        _liveTimer.Tick += async (_, _) => await LiveTickAsync();
        Closed += (_, _) => _liveTimer.Stop();
        Loaded += async (_, _) =>
        {
            Breathe(true);
            ShowCanary(CanarySetup.Placed > 0 ? await CanarySetup.ResyncAsync(_service, CancellationToken.None) : 0);
            await LiveTickAsync();
            _liveTimer.Start();
            await RefreshQuarantineAsync();
        };
    }

    private readonly Core.Quarantine.QuarantineStore _quarantine = new(Core.Quarantine.QuarantineStore.DefaultFolder);

    private string S(string key) => FindResource(key) as string ?? key;

    /// <summary>What the Administrator helper put in %ProgramData%\Nirapotta\Quarantine, as the service last listed it.</summary>
    private IReadOnlyList<Core.Quarantine.QuarantineEntry> _adminQuarantine = [];

    private bool IsQuarantined(string path, string sha) =>
        _quarantine.FindFile(path, sha) is not null
        || _adminQuarantine.Any(i => string.Equals(i.OriginalPath, path, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Sha256, sha, StringComparison.OrdinalIgnoreCase));

    /// <summary>One file in quarantine, as the list shows it.</summary>
    /// <param name="Admin">In the Administrator quarantine: restore and delete go through Windows' Administrator prompt.</param>
    public sealed record QuarantineView(string Id, string Name, string Detail, string RestoreName, string DeleteName, Core.Quarantine.QuarantineEntry Item, bool Admin)
    {
        /// <summary>What Narrator reads for the card: WPF names a list item by its ToString.</summary>
        public override string ToString() => $"{Name}. {Detail}";
    }

    private async Task RefreshQuarantineAsync()
    {
        // The service lists the Administrator quarantine (the app cannot read that folder); kept as it was when the service does not answer.
        if (await _service.TryGetAdminQuarantineAsync(CancellationToken.None) is { } admin)
        {
            _adminQuarantine = admin;
        }
        var culture = Culture;
        var items = _quarantine.List().Select(i => (Item: i.Entry(), Admin: false)).Concat(_adminQuarantine.Select(i => (Item: i, Admin: true))).OrderByDescending(x => x.Item.At).ToList();
        QuarantineList.ItemsSource = items.Select(x =>
        {
            var i = x.Item;
            var name = System.IO.Path.GetFileName(i.OriginalPath);
            var detail = string.Format(culture, S("Quarantine_Item"), i.OriginalPath, i.At.ToLocalTime().ToString("d MMM yyyy, HH:mm", culture), i.Rule ?? "") + (x.Admin ? S("Quarantine_AdminTag") : "");
            return new QuarantineView(i.Id, name, detail, string.Format(culture, S("A11y_Restore"), name), string.Format(culture, S("A11y_Delete"), name), i, x.Admin);
        }).ToList();
        QuarantineHeader.Visibility = items.Count > 0 || QuarantineMessage.Visibility == Visibility.Visible ? Visibility.Visible : Visibility.Collapsed;
        // Cards whose file is now in (or back out of) quarantine.
        foreach (var list in new[] { Alerts, Findings })
        {
            if (list.ItemsSource is IEnumerable<CheckView> views)
            {
                list.ItemsSource = views.Select(v => v.WithQuarantineState(IsQuarantined) with { JustArrived = false }).ToList();
            }
        }
    }

    private enum Gone
    {
        No,

        /// <summary>The file is in quarantine: it drops into the box, and the box shuts.</summary>
        Boxed,

        /// <summary>The command has ended: a tick.</summary>
        Stopped,
    }

    /// <param name="gone">What really happened to the threat; a picture only for what is done.</param>
    private void ShowQuarantineMessage(string text, Gone gone = Gone.No)
    {
        QuarantineTick.Hide();
        QuarantineBox.Hide();
        if (gone == Gone.Boxed)
        {
            QuarantineBox.Show();
        }
        else if (gone == Gone.Stopped)
        {
            QuarantineTick.Show(Core.Sign.Fine, "BandExcellentBrush");
        }
        QuarantineMessage.Text = text;
        QuarantineMessage.Visibility = Visibility.Visible;
        QuarantineHeader.Visibility = Visibility.Visible;
        LiveRegions.Announce(QuarantineMessage);
        QuarantineMessage.BringIntoView();
    }

    /// <summary>Asks first, every time; "Cancel" is the way out and nothing changes.</summary>
    private async Task<bool> ConfirmAsync(string title, string body, string yes)
    {
        var box = new Wpf.Ui.Controls.MessageBox
        {
            Owner = this,
            Title = title,
            Content = new System.Windows.Controls.TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, MaxWidth = 440, LineHeight = 22 },
            PrimaryButtonText = yes,
            CloseButtonText = S("Dialog_Cancel"),
        };
        return await box.ShowDialogAsync(true, CancellationToken.None) == Wpf.Ui.Controls.MessageBoxResult.Primary;
    }

    private async void OnQuarantine(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CheckView { QuarantinePath: { } path, QuarantineSha: { } sha } view)
        {
            return;
        }
        var culture = Culture;
        var name = System.IO.Path.GetFileName(path);
        if (!await ConfirmAsync(S("Quarantine_Confirm_Title"), string.Format(culture, S("Quarantine_Confirm"), name, path), S("Quarantine_Button")))
        {
            return;
        }
        if (sender is UIElement button)
        {
            button.IsEnabled = false;
        }
        var result = await Task.Run(() => Remediation.StopAndQuarantine(_quarantine, path, sha, view.Rule));
        var stopped = result.Stop.Stopped > 0 ? string.Format(culture, S("Quarantine_Stopped"), result.Stop.Stopped) : "";
        var refused = result.Stop.Refused > 0 ? string.Format(culture, S("Quarantine_RunningAsAdmin"), result.Stop.Refused) : "";
        var text = result.Outcome switch
        {
            Core.Quarantine.QuarantineOutcome.Done => string.Format(culture, S("Quarantine_Done"), name, stopped),
            Core.Quarantine.QuarantineOutcome.Changed => string.Format(culture, S("Quarantine_Changed"), name),
            Core.Quarantine.QuarantineOutcome.Missing => string.Format(culture, S("Quarantine_Missing"), name),
            Core.Quarantine.QuarantineOutcome.Denied => string.Format(culture, S("Quarantine_Denied"), name) + refused,
            Core.Quarantine.QuarantineOutcome.InUse => string.Format(culture, S("Quarantine_InUse"), name) + refused,
            _ => string.Format(culture, S("Quarantine_NotAllowed"), name),
        };
        ShowQuarantineMessage(text, result.Outcome == Core.Quarantine.QuarantineOutcome.Done ? Gone.Boxed : Gone.No);
        if (result.Outcome is Core.Quarantine.QuarantineOutcome.Denied or Core.Quarantine.QuarantineOutcome.InUse
            && await ConfirmAsync(S("Admin_Offer_Title"), string.Format(culture, S("Admin_Offer"), name, path), S("Admin_Offer_Button")))
        {
            ShowQuarantineMessage(string.Format(culture, S("Admin_Working"), name));
            var code = await AdminHelper.RunAsync(AdminHelper.Quarantine, path, sha);
            ShowQuarantineMessage(code switch
            {
                0 => string.Format(culture, S("Quarantine_Done"), name, ""),
                AdminHelper.Missing => S("Fix_Missing"),
                AdminHelper.Cancelled => S("Admin_Cancelled"),
                AdminHelper.NotFlagged => string.Format(culture, S("Admin_NotFlagged"), name),
                AdminHelper.NoService => S("Admin_NoService"),
                AdminHelper.Outcome + (int)Core.Quarantine.QuarantineOutcome.Changed => string.Format(culture, S("Quarantine_Changed"), name),
                AdminHelper.Outcome + (int)Core.Quarantine.QuarantineOutcome.Missing => string.Format(culture, S("Quarantine_Missing"), name),
                AdminHelper.Outcome + (int)Core.Quarantine.QuarantineOutcome.NotAllowed => string.Format(culture, S("Admin_NotAllowed"), name),
                AdminHelper.Outcome + (int)Core.Quarantine.QuarantineOutcome.InUse => string.Format(culture, S("Admin_InUse"), name),
                _ => string.Format(culture, S("Admin_Denied"), name),
            }, code == 0 ? Gone.Boxed : Gone.No);
        }
        await RefreshQuarantineAsync();
        if (sender is UIElement again)
        {
            again.IsEnabled = true;
        }
    }

    /// <summary>"Stop this command" (decision 042): ends this one flagged process, asking first.</summary>
    private async void OnStopCommand(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not CheckView { Process: { } process } view)
        {
            return;
        }
        var culture = Culture;
        var name = System.IO.Path.GetFileName(process.Image);
        var pid = process.Pid.ToString(culture);
        if (!await ConfirmAsync(S("Stop_Confirm_Title"), string.Format(culture, S("Stop_Confirm"), name, view.Command ?? "", pid), S("Stop_Button")))
        {
            return;
        }
        if (sender is UIElement button)
        {
            button.IsEnabled = false;
        }
        var result = await Task.Run(() => NativeProcess.StopOne(process.Pid, process.Started, process.Image));
        if (result == NativeProcess.StopOneResult.Refused
            && await ConfirmAsync(S("Stop_Admin_Title"), string.Format(culture, S("Stop_Admin_Offer"), name), S("Stop_Admin_Button")))
        {
            ShowQuarantineMessage(string.Format(culture, S("Admin_Working"), name));
            var code = await AdminHelper.RunAsync(AdminHelper.Stop, process.Pid.ToString(System.Globalization.CultureInfo.InvariantCulture), process.Started.ToString(System.Globalization.CultureInfo.InvariantCulture));
            ShowQuarantineMessage(code switch
            {
                0 => string.Format(culture, S("Stop_Done"), name),
                AdminHelper.StopGone => string.Format(culture, S("Stop_Gone"), name),
                AdminHelper.Missing => S("Fix_Missing"),
                AdminHelper.Cancelled => S("Admin_Cancelled"),
                AdminHelper.NotFlagged => S("Stop_NotFlagged"),
                AdminHelper.NoService => S("Stop_NoService"),
                _ => string.Format(culture, S("Stop_Refused"), name),
            }, code == 0 ? Gone.Stopped : Gone.No);
        }
        else
        {
            ShowQuarantineMessage(result switch
            {
                NativeProcess.StopOneResult.Stopped => string.Format(culture, S("Stop_Done"), name),
                NativeProcess.StopOneResult.Gone => string.Format(culture, S("Stop_Gone"), name),
                _ => string.Format(culture, S("Quarantine_RunningAsAdmin"), 1).TrimStart(),
            }, result == NativeProcess.StopOneResult.Stopped ? Gone.Stopped : Gone.No);
        }
        if (sender is UIElement again)
        {
            again.IsEnabled = true;
        }
    }

    private async void OnRestore(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not QuarantineView q)
        {
            return;
        }
        var culture = Culture;
        if (!await ConfirmAsync(S("Restore_Confirm_Title"), string.Format(culture, S("Restore_Confirm"), q.Name, q.Item.OriginalPath, q.Item.Rule ?? ""), S("Quarantine_Restore")))
        {
            return;
        }
        Core.Quarantine.QuarantineOutcome? outcome;
        if (q.Admin)
        {
            var code = await AdminHelper.RunAsync(AdminHelper.Restore, q.Id);
            outcome = code switch
            {
                0 => Core.Quarantine.QuarantineOutcome.Done,
                >= AdminHelper.Outcome and < AdminHelper.Outcome + 10 => (Core.Quarantine.QuarantineOutcome)(code - AdminHelper.Outcome),
                _ => null,
            };
            if (code == AdminHelper.Cancelled)
            {
                ShowQuarantineMessage(S("Admin_Cancelled"));
                return;
            }
        }
        else
        {
            outcome = await Task.Run(() => _quarantine.Restore(q.Id));
        }
        ShowQuarantineMessage(outcome switch
        {
            Core.Quarantine.QuarantineOutcome.Done => string.Format(culture, S("Restore_Done"), q.Name, q.Item.OriginalPath),
            Core.Quarantine.QuarantineOutcome.Occupied => string.Format(culture, S("Restore_Occupied"), q.Name),
            Core.Quarantine.QuarantineOutcome.Damaged => string.Format(culture, S("Restore_Damaged"), q.Name),
            Core.Quarantine.QuarantineOutcome.Denied => string.Format(culture, S("Restore_Denied"), q.Name),
            Core.Quarantine.QuarantineOutcome.NotAllowed when q.Admin => string.Format(culture, S("Admin_RestoreMoved"), q.Name),
            Core.Quarantine.QuarantineOutcome.Missing when q.Admin => string.Format(culture, S("Admin_RestoreNoFolder"), q.Name),
            _ => string.Format(culture, S("Restore_Failed"), q.Name),
        });
        await RefreshQuarantineAsync();
    }

    private async void OnDeleteQuarantined(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not QuarantineView q)
        {
            return;
        }
        var culture = Culture;
        if (!await ConfirmAsync(S("Delete_Confirm_Title"), string.Format(culture, S("Delete_Confirm"), q.Name), S("Quarantine_Delete")))
        {
            return;
        }
        if (q.Admin)
        {
            var code = await AdminHelper.RunAsync(AdminHelper.Delete, q.Id);
            ShowQuarantineMessage(code switch
            {
                0 => string.Format(culture, S("Delete_Done"), q.Name),
                AdminHelper.Cancelled => S("Admin_Cancelled"),
                _ => string.Format(culture, S("Admin_DeleteFailed"), q.Name),
            });
        }
        else if (await Task.Run(() => _quarantine.Delete(q.Id)))
        {
            ShowQuarantineMessage(string.Format(culture, S("Delete_Done"), q.Name));
        }
        await RefreshQuarantineAsync();
    }

    private static CultureInfo Culture =>
        App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");

    /// <summary>Not installed (the app was opened straight from the unzipped folder) or only not running: different things to do.</summary>
    private static string ServiceDownText
    {
        get
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\NirapottaService");
            return key is null ? "Home_ServiceMissing" : "Home_ServiceDown";
        }
    }

    private async Task<ServiceStatus?> RefreshServiceStatusAsync()
    {
        var status = await _service.TryGetStatusAsync(CancellationToken.None);
        if (status is null)
        {
            ServiceStatusText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, ServiceDownText);
            WatchPanel.Visibility = Visibility.Collapsed;
            return null;
        }
        var culture = Culture;
        var format = (string)FindResource("Home_ServiceUp");
        // Every 5 seconds: change the page only when something changed (CI measures the cost).
        SetText(ServiceStatusText, string.Format(culture, format, status.ServiceVersion, status.EventCount.ToString("N0", culture)));
        SetText(WatchText, (string)FindResource(status.Watching ? "Live_Watching" : "Live_NotWatching"));
        WatchPanel.Visibility = Visibility.Visible;
        WatchDot.Visibility = status.Watching ? Visibility.Visible : Visibility.Collapsed;
        if (status.Watching)
        {
            WatchDot.Pulse();
        }
        return status;
    }

    private static void SetText(System.Windows.Controls.TextBlock block, string text)
    {
        if (!string.Equals(block.Text, text, StringComparison.Ordinal))
        {
            block.Text = text;
        }
    }

    // Real-time watch on the home page: every few seconds one small status message; the alert
    // list only when a newer alert exists, the score only when it changed.
    private readonly System.Windows.Threading.DispatcherTimer _liveTimer;
    private bool _liveBusy;
    private long? _alertsUpTo;
    private DateTimeOffset? _alertsFetched;
    private int? _shownScore;
    private string? _alertsShown;

    private async Task LiveTickAsync()
    {
        if (_liveBusy || WindowState == WindowState.Minimized)
        {
            return;
        }
        _liveBusy = true;
        try
        {
            var status = await RefreshServiceStatusAsync();
            if (status is null)
            {
                return;
            }
            var culture = Culture;
            var now = DateTimeOffset.UtcNow;
            if (LivePoll.ShouldFetchAlerts(status.LastAlertId, _alertsUpTo, _alertsFetched, now))
            {
                var before = _alertsUpTo;
                var alerts = await RefreshAlertsAsync();
                if (alerts is not null)
                {
                    _alertsUpTo = status.LastAlertId;
                    _alertsFetched = now;
                    if (before is { } upTo && alerts.Any(a => a.Id > upTo && Core.Notifications.NotificationPolicy.For(a.Severity) != Core.Notifications.Delivery.InApp))
                    {
                        Warn((string)FindResource("Live_NewAlert"));
                    }
                }
            }
            if (status.LiveScore is { } live && live != _shownScore)
            {
                var fell = LivePoll.Fell(_shownScore, live);
                ShowScore(live, culture);
                NotScannedCard.Visibility = Visibility.Collapsed;
                if (fell)
                {
                    Warn(string.Format(culture, (string)FindResource("Live_Dropped"), live));
                }
            }
            if (status.LiveScoreAt is { } at && _shownScore is not null)
            {
                SetText(LiveNote, string.Format(culture, (string)FindResource("Live_Note"), at.ToLocalTime().ToString("t", culture)));
                LiveNote.Visibility = Visibility.Visible;
            }
        }
        finally
        {
            _liveBusy = false;
        }
    }

    private void Warn(string text)
    {
        ScoreTick.Hide();
        LiveWarningText.Text = text;
        LiveWarning.Visibility = Visibility.Visible;
        Motion.Reveal(LiveWarning); // comes in once and stays; never a flash
        LiveRegions.Announce(LiveWarningText);
    }

    private async void OnScan(object sender, RoutedEventArgs e) => await ScanAsync();

    private async Task ScanAsync()
    {
        ScanButton.IsEnabled = false;
        ScanMessage.Visibility = Visibility.Visible;
        ScanMessage.Tag = null;
        ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Scan_Running");
        ScoreTick.Hide();
        Radar.Start();
        try
        {
            var reply = await _service.ScanAsync(
                () => Dispatcher.InvokeAsync(() =>
                {
                    // Not after the scan ended, and read aloud once.
                    if (!ScanButton.IsEnabled && !Equals(ScanMessage.Tag, "slow"))
                    {
                        ScanMessage.Tag = "slow";
                        ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Scan_Slow");
                        LiveRegions.Announce(ScanMessage);
                    }
                }),
                CancellationToken.None);
            if (reply.Result is not { } scan)
            {
                ScanMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, reply.Problem switch
                {
                    ScanProblem.NotReached => ServiceDownText,
                    ScanProblem.TooLong => "Scan_TooLong",
                    _ => "Scan_Failed",
                });
                LiveRegions.Announce(ScanMessage);
                return;
            }
            var settings = App.Current.Settings;
            var culture = settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            Radar.Stop();
            var gaugeMoves = scan.Assessment.Score != _shownScore;
            ShowScore(scan.Assessment.Score, culture);
            if (Core.Reassurance.Earned(scan.Assessment.Score, scan.Assessment.Findings, scan.Checks))
            {
                ScoreTick.Show(Core.Sign.Fine, $"Band{Core.SecurityScore.BandOf(scan.Assessment.Score)}Brush", gaugeMoves ? Motion.Time("MotionGaugeMs") : default);
            }
            _cardsArrive = DateTime.UtcNow + TimeSpan.FromSeconds(1);
            _cardsSeen = 0;
            LiveWarning.Visibility = Visibility.Collapsed;

            var startup = scan.Assessment.Findings.Where(f => f.CheckId is null).ToList();
            AutorunSummary.Text = string.Format(culture, (string)FindResource(startup.Count == 0 ? "Autoruns_Clean" : "Autoruns_Summary"), scan.Assessment.AutorunCount, startup.Count, scan.Assessment.ProcessCount);
            AutorunSummary.Visibility = Visibility.Visible;
            var feedNote = scan.Assessment switch
            {
                { FeedChecked: false } => (string)FindResource("Autoruns_NoFeed"),
                { StaleFeedMade: { } made } => string.Format(culture, (string)FindResource("Autoruns_OldFeed"), made.ToLocalTime().ToString("d MMMM yyyy", culture)),
                _ => null,
            };
            FeedNote.Text = feedNote ?? "";
            FeedNote.Visibility = feedNote is null ? Visibility.Collapsed : Visibility.Visible;
            Findings.ItemsSource = startup.Select(f => CheckPresenter.PresentFinding(f, FindResource, settings.Language).WithQuarantineState(IsQuarantined)).ToList();

            // Most worrying checks first; simple mode shows only those that need attention.
            _lastChecks = scan.Checks;
            Results.ItemsSource = scan.Checks
                .Where(c => !App.Current.Settings.SimpleMode || c.Status is CheckStatus.Fail or CheckStatus.Warning)
                .OrderBy(c => c.Status switch { CheckStatus.Fail => 0, CheckStatus.Warning => 1, CheckStatus.Unknown => 2, CheckStatus.NotApplicable => 3, _ => 4 })
                .Select(c => CheckPresenter.Present(c, FindResource, culture)).ToList();
            ShowFixes(scan.Checks);
            NotScannedCard.Visibility = Visibility.Collapsed;
            ScanMessage.Visibility = Visibility.Collapsed;
            ScanButton.SetResourceReference(ContentProperty, "Scan_Again");
            await LiveTickAsync();
        }
        finally
        {
            Radar.Stop();
            ScanButton.IsEnabled = true;
        }
    }

    // Cards slide in only for a scan the user just asked for, or an alert that has just come; not when a list refreshes by itself.
    private DateTime _cardsArrive;
    private int _cardsSeen;

    private void OnCardLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement card)
        {
            return;
        }
        if (DateTime.UtcNow < _cardsArrive)
        {
            Motion.Reveal(card, Math.Min(_cardsSeen++, 10));
        }
        else if (card.DataContext is CheckView { JustArrived: true })
        {
            Motion.Reveal(card);
        }
    }

    private IReadOnlyList<CheckResult> _lastChecks = [];

    /// <summary>Day 22: simple mode hides the technical parts and the checks that are fine.</summary>
    private void ApplySimpleMode()
    {
        var simple = App.Current.Settings.SimpleMode;
        ExportButton.Visibility = simple ? Visibility.Collapsed : Visibility.Visible;
        ServiceStatusText.Visibility = simple ? Visibility.Collapsed : Visibility.Visible;
        if (_lastChecks.Count > 0)
        {
            var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            Results.ItemsSource = _lastChecks
                .Where(c => !simple || c.Status is CheckStatus.Fail or CheckStatus.Warning)
                .OrderBy(c => c.Status switch { CheckStatus.Fail => 0, CheckStatus.Warning => 1, CheckStatus.Unknown => 2, CheckStatus.NotApplicable => 3, _ => 4 })
                .Select(c => CheckPresenter.Present(c, FindResource, culture)).ToList();
        }
    }

    private void OnSimpleModeToggled(object sender, RoutedEventArgs e)
    {
        App.Current.UpdateSettings(App.Current.Settings with { SimpleMode = SimpleToggle.IsChecked == true });
        ApplySimpleMode();
    }

    private static readonly Lazy<Core.Lessons.LessonBook> Lessons = new(Core.Lessons.LessonBook.LoadEmbedded);
    private int _tipOffset;

    private void ShowTip()
    {
        var lesson = Lessons.Value.ForDay(DateOnly.FromDateTime(DateTime.Now), _tipOffset);
        var english = App.Current.Settings.Language == UserSettings.English;
        TipTitle.Text = english ? lesson.Title.En : lesson.Title.Bn;
        TipBody.Text = english ? lesson.Body.En : lesson.Body.Bn;
    }

    private void OnNextTip(object sender, RoutedEventArgs e)
    {
        _tipOffset++;
        ShowTip();
        Motion.Next(TipPage);
    }

    private IReadOnlyList<string> _fixes = [];

    private void ShowFixes(IReadOnlyList<CheckResult> checks)
    {
        _fixes = Core.Fixes.FixPlanner.For(checks);
        var restart = Core.Fixes.FixPlanner.NeedsRestart(checks, _fixes);
        FixList.ItemsSource = _fixes.Select(f => (string)FindResource(f == Core.Fixes.FixPlanner.Uac && restart ? "Fix_uac_Restart" : $"Fix_{f}")).ToList();
        FixCard.Visibility = _fixes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <param name="held">Every setting asked for is really on now: only then the tick.</param>
    private void ShowFixMessage(string key, bool held = false, string more = "")
    {
        if (held)
        {
            FixSign.Show(Core.Sign.Fine, "BandExcellentBrush");
        }
        else
        {
            FixSign.Hide();
        }
        FixMessage.Text = (string)FindResource(key) + more;
        FixMessage.Visibility = Visibility.Visible;
        LiveRegions.Announce(FixMessage);
    }

    /// <summary>
    /// The service's program does the changes ("--fix"), started with Windows' administrator prompt:
    /// the user approves each time, and the service never changes settings for a pipe request.
    /// </summary>
    private async void OnFix(object sender, RoutedEventArgs e)
    {
        if (_fixes.Count == 0)
        {
            return;
        }
        var helper = System.IO.Path.GetFullPath(System.IO.Path.Combine(AppContext.BaseDirectory, "..", "Service", "Nirapotta.Service.exe"));
        if (!System.IO.File.Exists(helper))
        {
            ShowFixMessage("Fix_Missing");
            return;
        }
        FixButton.IsEnabled = false;
        ShowFixMessage("Fix_Working");
        var before = _shownScore;
        try
        {
            using var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(helper, "--fix " + string.Join(',', _fixes))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = System.Diagnostics.ProcessWindowStyle.Hidden,
            });
            if (p is null)
            {
                ShowFixMessage("Fix_Missing");
                return;
            }
            await p.WaitForExitAsync();
            var allHeld = p.ExitCode == 0;
            await ScanAsync(); // shows what Windows really has now
            // The gauge is above, usually out of sight from here: the message says what the score did.
            var rose = before < _shownScore ? string.Format(Culture, (string)FindResource("Fix_Score"), before, _shownScore) : "";
            ShowFixMessage(allHeld ? "Fix_Done" : "Fix_Partly", allHeld, rose);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            ShowFixMessage("Fix_Cancelled"); // "No" at the administrator prompt
        }
        finally
        {
            FixButton.IsEnabled = true;
        }
    }

    /// <param name="turnedOn">Just now, by the user: the tick draws itself. When the window opens it only stands there.</param>
    private void ShowCanary(int watched, string? messageKey = null, string? error = null, bool turnedOn = false)
    {
        var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
        var on = CanarySetup.Placed > 0;
        CanaryStatus.Text = messageKey is not null
            ? string.Format(culture, (string)FindResource(messageKey), error ?? "")
            : on ? string.Format(culture, (string)FindResource("Canary_StatusOn"), watched) : (string)FindResource("Canary_StatusOff");
        // Only when the service itself says that it watches them.
        if (on && messageKey is null && watched > 0)
        {
            CanarySign.Show(Core.Sign.Fine, "BandExcellentBrush", moving: turnedOn);
        }
        else
        {
            CanarySign.Hide();
        }
        CanaryButton.SetResourceReference(ContentProperty, on ? "Canary_TurnOff" : "Canary_TurnOn");
        CanaryButton.Appearance = on ? Wpf.Ui.Controls.ControlAppearance.Secondary : Wpf.Ui.Controls.ControlAppearance.Primary;
    }

    private async void OnCanaryToggle(object sender, RoutedEventArgs e)
    {
        CanaryButton.IsEnabled = false;
        try
        {
            if (CanarySetup.Placed > 0)
            {
                var off = await CanarySetup.TurnOffAsync(_service, CancellationToken.None);
                ShowCanary(0, off switch { CanarySetup.Outcome.ServiceDown => "Canary_ServiceDown", CanarySetup.Outcome.Blocked => "Canary_Blocked", _ => null });
            }
            else
            {
                var (outcome, count, error) = await CanarySetup.TurnOnAsync(_service, CancellationToken.None);
                ShowCanary(count, outcome switch { CanarySetup.Outcome.ServiceDown => "Canary_ServiceDown", CanarySetup.Outcome.Blocked => "Canary_Blocked", _ => null }, error, turnedOn: true);
            }
        }
        finally
        {
            CanaryButton.IsEnabled = true;
            LiveRegions.Announce(CanaryStatus);
        }
    }

    private async void OnCheckLink(object sender, RoutedEventArgs e) => await CheckLinkAsync();

    private async void OnLinkKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            await CheckLinkAsync();
        }
    }

    /// <summary>The service checks it (it has the threat list); the link is never opened, stored or logged.</summary>
    private async Task CheckLinkAsync()
    {
        var text = LinkInput.Text.Trim();
        if (text.Length == 0 || !LinkButton.IsEnabled)
        {
            return;
        }
        LinkButton.IsEnabled = false;
        // The last answer is not about this link; its place is kept, so nothing jumps.
        Vanish(LinkVerdictText);
        Vanish(LinkTarget);
        LinkSign.Look();
        try
        {
            var report = await _service.TryCheckLinkAsync(text, CancellationToken.None);
            var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            var (verdictKey, brushKey) = report?.Verdict switch
            {
                null => ("Link_ServiceDown", "TextMutedBrush"),
                Core.Links.LinkVerdict.Danger => ("Link_Verdict_Danger", "BandCriticalBrush"),
                Core.Links.LinkVerdict.Caution => ("Link_Verdict_Caution", "BandNeedsAttentionBrush"),
                Core.Links.LinkVerdict.NoKnownSigns => ("Link_Verdict_NoKnownSigns", "BandGoodBrush"),
                _ => ("Link_Verdict_NotALink", "TextMutedBrush"),
            };
            LinkVerdictText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, verdictKey);
            LinkVerdictText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brushKey);
            LinkVerdictText.Visibility = Visibility.Visible;
            switch (report?.Verdict)
            {
                case Core.Links.LinkVerdict.Danger:
                    LinkSign.Show(Core.Sign.Danger, brushKey);
                    break;
                case Core.Links.LinkVerdict.Caution:
                    LinkSign.Show(Core.Sign.Caution, brushKey);
                    break;
                case Core.Links.LinkVerdict.NoKnownSigns:
                    LinkSign.Show(Core.Sign.NothingFound, brushKey); // a lens, not a tick: it does not prove the link safe
                    break;
                default:
                    LinkSign.Hide();
                    break;
            }
            LiveRegions.Announce(LinkVerdictText);
            var hasHost = report?.Host is { Length: > 0 };
            LinkTarget.Text = !hasHost ? "" : report switch
            {
                { FeedChecked: false } => string.Format(culture, (string)FindResource("Link_TargetNoFeed"), report.Host),
                { StaleFeedMade: { } made } => string.Format(culture, (string)FindResource("Link_TargetOldFeed"), report.Host, made.ToLocalTime().ToString("d MMMM yyyy", culture)),
                _ => string.Format(culture, (string)FindResource("Link_Target"), report!.Host),
            };
            LinkTarget.Visibility = hasHost ? Visibility.Visible : Visibility.Collapsed;
            LinkFindings.ItemsSource = report?.Findings.Select(f => CheckPresenter.PresentLink(f, FindResource, culture)).ToList();
            LinkAdvice.Visibility = hasHost ? Visibility.Visible : Visibility.Collapsed;
        }
        finally
        {
            LinkSign.StopLooking();
            LinkButton.IsEnabled = true;
        }
    }

    private static void Vanish(UIElement shown)
    {
        if (shown.Visibility == Visibility.Visible)
        {
            shown.Visibility = Visibility.Hidden;
        }
    }

    private async Task<IReadOnlyList<AlertDto>?> RefreshAlertsAsync()
    {
        var alerts = await _service.TryGetAlertsAsync(CancellationToken.None);
        if (alerts is null)
        {
            return null; // service down; the status line already says so
        }
        AlertsHeader.Visibility = Visibility.Visible;
        AlertsNone.Visibility = alerts.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        // The cards are rebuilt only when the list changed: drawing them is the costly part.
        var shown = string.Join(',', alerts.Select(a => a.Id)) + "|" + App.Current.Settings.Language;
        if (shown != _alertsShown)
        {
            _alertsShown = shown;
            var upTo = _alertsUpTo ?? long.MaxValue; // the first list: nothing in it has "just come"
            Alerts.ItemsSource = alerts.Select(a => CheckPresenter.PresentAlert(a, FindResource, Culture).WithQuarantineState(IsQuarantined) with { JustArrived = a.Id > upTo }).ToList();
        }
        return alerts;
    }

    /// <summary>Windows "Animation effects" (Settings → Accessibility → Visual effects); off means no motion.</summary>
    private static bool MotionAllowed => Motion.Allowed;

    private bool _breathing;

    private void OnSystemParameterChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.ClientAreaAnimation))
        {
            Dispatcher.InvokeAsync(() =>
            {
                Breathe(WindowState != WindowState.Minimized);
                if (!MotionAllowed)
                {
                    Radar.Stop();
                    LinkSign.StopLooking();
                    PwnedSign.StopLooking();
                }
            });
        }
    }

    private void ShowScore(int score, CultureInfo culture)
    {
        ScoreTick.Hide(); // Shown again only by a finished scan that earned it.
        var before = _shownScore;
        _shownScore = score;
        var band = Core.SecurityScore.BandOf(score);
        var brushKey = $"Band{band}Brush";
        // Resource references, not brushes: they follow the light/dark swap in App.
        BandText.Text = (string)FindResource($"Band_{band}");
        BandText.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brushKey);
        ShieldPath.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, brushKey);
        Gauge.SetResourceReference(ScoreGauge.ArcBrushProperty, brushKey);
        ScorePanel.Visibility = Visibility.Visible;

        // Decision 051: what the user's own change was worth, once the gauge has arrived.
        ScoreRose.Visibility = before < score ? Visibility.Visible : Visibility.Collapsed;
        if (before < score)
        {
            ScoreRose.Text = string.Format(culture, (string)FindResource("Score_Rose"), before, score);
            ScoreRose.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brushKey);
            Motion.Reveal(ScoreRose, Motion.Time("MotionGaugeMs"));
        }

        // The arc goes from the score shown before to the new one in MotionGaugeMs, on the shared curve, and the number with it.
        Gauge.SetResourceReference(ScoreGauge.StartDegreesProperty, "MotionGaugeStartDeg");
        Gauge.SetResourceReference(ScoreGauge.FullSweepDegreesProperty, "MotionGaugeSweepDeg");
        Gauge.NumberCulture = culture;
        Gauge.From = before ?? 0;
        Gauge.Score = score;
        Gauge.Visibility = Visibility.Visible;
        Gauge.Announce(string.Format(culture, (string)FindResource("Score_Spoken"), score, BandText.Text));
        Gauge.BeginAnimation(ScoreGauge.ProgressProperty, null);
        if (!MotionAllowed)
        {
            Gauge.Progress = 1;
            Gauge.InvalidateVisual();
            return;
        }
        Gauge.Progress = 0;
        var ms = TimeSpan.FromMilliseconds((double)FindResource("MotionGaugeMs"));
        var fill = new System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames { FillBehavior = System.Windows.Media.Animation.FillBehavior.HoldEnd };
        fill.KeyFrames.Add(new System.Windows.Media.Animation.SplineDoubleKeyFrame(1, System.Windows.Media.Animation.KeyTime.FromTimeSpan(ms), (System.Windows.Media.Animation.KeySpline)FindResource("MotionGaugeEasing")));
        Gauge.BeginAnimation(ScoreGauge.ProgressProperty, fill);
    }

    /// <summary>
    /// The shield's slow breath (1.0 → MotionBreathScale and back), only while the window is
    /// shown and motion is allowed. Already breathing: left alone, so maximizing does not
    /// make the shield jump back to its starting size.
    /// </summary>
    private void Breathe(bool on)
    {
        on = on && MotionAllowed;
        if (on == _breathing)
        {
            return;
        }
        _breathing = on;
        if (!on)
        {
            ShieldScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, null);
            ShieldScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, null);
            return;
        }
        var breath = new System.Windows.Media.Animation.DoubleAnimation(1, (double)FindResource("MotionBreathScale"), TimeSpan.FromMilliseconds((double)FindResource("MotionBreathMs") / 2))
        {
            AutoReverse = true,
            RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
            EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut },
        };
        ShieldScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, breath);
        ShieldScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, breath);
    }

    private async void OnExportLog(object sender, RoutedEventArgs e)
    {
        ExportButton.IsEnabled = false;
        ExportMessage.Visibility = Visibility.Visible;
        ExportMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Log_Exporting");
        try
        {
            var log = await _service.TryGetAllEventsAsync(CancellationToken.None);
            if (log is not { } l)
            {
                ExportMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Log_ExportFailed");
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = $"nirapotta-log-{DateTime.Now:yyyy-MM-dd}.json",
                Filter = "JSON (*.json)|*.json",
                DefaultExt = ".json",
            };
            if (dialog.ShowDialog(this) != true)
            {
                ExportMessage.Visibility = Visibility.Collapsed;
                return;
            }
            var version = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "0.0.0";
            var bytes = Nirapotta.Core.Storage.EventExport.Build("windows", version, DateTimeOffset.UtcNow, l.Events, l.Chain);
            await System.IO.File.WriteAllBytesAsync(dialog.FileName, bytes);
            var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            var intact = l.Chain.Ok && Nirapotta.Core.Storage.EventChain.Verify(l.Events).Ok;
            ExportMessage.Text = string.Format(culture, (string)FindResource(intact ? "Log_ExportedIntact" : "Log_ExportedBroken"), l.Events.Count.ToString("N0", culture));
            LiveRegions.Announce(ExportMessage);
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
        {
            ExportMessage.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Log_ExportFailed");
        }
        finally
        {
            ExportButton.IsEnabled = true;
        }
    }

    private void OnReviewConsent(object sender, RoutedEventArgs e) =>
        App.SwitchWindow(this, new OnboardingWindow(startStep: 2));

    private void OnPrivacyPolicy(object sender, RoutedEventArgs e) => App.OpenPrivacyPolicy();

    // One client for the app's life; the check sends only a 5-character hash prefix.
    private static readonly System.Net.Http.HttpClient PwnedHttp = new() { Timeout = TimeSpan.FromSeconds(15) };

    private async void OnPwnedCheck(object sender, RoutedEventArgs e) => await CheckPwnedAsync();

    private async void OnPwnedKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == System.Windows.Input.Key.Enter)
        {
            e.Handled = true;
            await CheckPwnedAsync();
        }
    }

    private async Task CheckPwnedAsync()
    {
        var password = PwnedInput.Password;
        if (password.Length == 0 || !PwnedButton.IsEnabled)
        {
            return;
        }
        PwnedButton.IsEnabled = false;
        Vanish(PwnedResult);
        PwnedSign.Look();
        try
        {
            var count = await Core.Passwords.PwnedPasswords.CheckAsync(PwnedHttp, password, CancellationToken.None);
            PwnedInput.Clear(); // never kept
            var culture = App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");
            var (key, brush) = count switch
            {
                null => ("Pwned_Unreachable", "TextMutedBrush"),
                0 => ("Pwned_NotFound", "BandGoodBrush"),
                _ => ("Pwned_Found", "BandCriticalBrush"),
            };
            PwnedResult.Text = string.Format(culture, (string)FindResource(key), (count ?? 0).ToString("N0", culture));
            PwnedResult.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, brush);
            PwnedResult.Visibility = Visibility.Visible;
            if (count is { } times)
            {
                PwnedSign.Show(times > 0 ? Core.Sign.Danger : Core.Sign.NothingFound, brush);
            }
            else
            {
                PwnedSign.Hide();
            }
            LiveRegions.Announce(PwnedResult);
        }
        finally
        {
            PwnedSign.StopLooking();
            PwnedButton.IsEnabled = true;
        }
    }

    /// <summary>E-mail breaches: the user types the address on Have I Been Pwned's own site; Nirapotta sends nothing.</summary>
    private void OnPwnedEmail(object sender, RoutedEventArgs e) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("https://haveibeenpwned.com/") { UseShellExecute = true });
}
