using System.Windows;
using Nirapotta.Core.Settings;
using Wpf.Ui.Appearance;

namespace Nirapotta.App;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Application lifetime: released in OnExit.")]
public partial class App : Application
{
    /// <summary>Started at sign-in by the installer's Run entry: only the tray icon, no window.</summary>
    public const string TrayArgument = "--tray";

    // One app per signed-in user. A second start asks the first one to show its window.
    private const string InstanceName = @"Local\Nirapotta.App.v1";
    private const string ShowEventName = @"Local\Nirapotta.App.v1.Show";

    private Mutex? _instance;
    private EventWaitHandle? _showRequest;
    private RegisteredWaitHandle? _showWait;
    private TrayHost? _tray;
    private SensorWatcher? _sensors;

    /// <summary>Decision 043: camera, microphone and location use; null without consent.</summary>
    internal SensorWatcher? Sensors => _sensors;

    /// <summary>Raised (on the watcher's thread) after every look at the records.</summary>
    public event EventHandler? SensorsChanged;

    /// <summary>
    /// "--sensor-watch &lt;seconds&gt; &lt;log file&gt;": the camera and microphone watch and its pop-ups
    /// without the window (CI on real Windows). Writes "ready" after the first look, then a line
    /// per change and per pop-up shown.
    /// </summary>
    public const string SensorWatchArgument = "--sensor-watch";

    /// <summary>"--data-list &lt;file&gt;": today's internet data by program (decision 047), without the window (CI on real Windows).</summary>
    public const string DataListArgument = "--data-list";

    public UserSettings Settings { get; private set; } = new();

    public static new App Current => (App)Application.Current;

    /// <summary>"--canary on" / "--canary off": the ransomware early warning without the window (CI, scripts).</summary>
    public const string CanaryArgument = "--canary";

    /// <summary>
    /// "--quarantine &lt;path&gt; &lt;sha256&gt;" and "--restore &lt;id&gt;": stop and quarantine without the window
    /// (CI, scripts), with the same rights and checks as the button. Exit code 0 when done,
    /// 10 + <see cref="Core.Quarantine.QuarantineOutcome"/> otherwise, 2 for a wrong command line.
    /// </summary>
    public const string QuarantineArgument = "--quarantine";

    public const string RestoreArgument = "--restore";

    private static int RunQuarantineCommand(string[] args)
    {
        var store = new Core.Quarantine.QuarantineStore(Core.Quarantine.QuarantineStore.DefaultFolder);
        var outcome = args switch
        {
            [QuarantineArgument, var path, var sha] => Remediation.StopAndQuarantine(store, path, sha, null).Outcome,
            [RestoreArgument, var id] => store.Restore(id),
            _ => (Core.Quarantine.QuarantineOutcome?)null,
        };
        return outcome switch
        {
            null => 2,
            Core.Quarantine.QuarantineOutcome.Done => 0,
            { } o => 10 + (int)o,
        };
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 && (string.Equals(e.Args[0], QuarantineArgument, StringComparison.OrdinalIgnoreCase) || string.Equals(e.Args[0], RestoreArgument, StringComparison.OrdinalIgnoreCase)))
        {
            Shutdown(RunQuarantineCommand([e.Args[0].ToLowerInvariant(), .. e.Args[1..]]));
            return;
        }
        var canary = Array.FindIndex(e.Args, a => string.Equals(a, CanaryArgument, StringComparison.OrdinalIgnoreCase));
        if (canary >= 0)
        {
            Shutdown(RunCanaryCommand(canary + 1 < e.Args.Length ? e.Args[canary + 1] : ""));
            return;
        }
        if (e.Args.Length == 3 && string.Equals(e.Args[0], SensorWatchArgument, StringComparison.OrdinalIgnoreCase))
        {
            RunSensorWatch(e.Args[1], e.Args[2]);
            return;
        }
        if (e.Args.Length == 2 && string.Equals(e.Args[0], DataListArgument, StringComparison.OrdinalIgnoreCase))
        {
            Shutdown(RunDataList(e.Args[1]));
            return;
        }
        var trayOnly = e.Args.Contains(TrayArgument, StringComparer.OrdinalIgnoreCase);
        _instance = new Mutex(initiallyOwned: true, InstanceName, out var first);
        _showRequest = new EventWaitHandle(false, EventResetMode.AutoReset, ShowEventName);
        if (!first)
        {
            if (!trayOnly)
            {
                _showRequest.Set();
            }
            Shutdown();
            return;
        }
        // Closing the window leaves the tray icon running; "Exit" in its menu ends the app.
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _showWait = ThreadPool.RegisterWaitForSingleObject(_showRequest, (_, _) => Dispatcher.InvokeAsync(ShowMain), null, Timeout.Infinite, executeOnlyOnce: false);
        ApplicationThemeManager.Changed += (theme, _) => SwapTheme(theme);
        ApplicationThemeManager.ApplySystemTheme();
        SwapTheme(ApplicationThemeManager.GetAppTheme());

        Settings = SettingsStore.Load(SettingsStore.DefaultPath);
        ApplyPreferences(Settings);

        _tray = new TrayHost(ShowMain, ExitApp);
        UpdateSensorWatch();
        if (!trayOnly)
        {
            ShowMain();
        }
    }

    /// <summary>
    /// Day 23: with a Windows contrast theme on, the colours come from it (Tokens.HighContrast.xaml,
    /// generated from design/design-tokens.json); our own palette would ignore the user's choice.
    /// </summary>
    private static string TokenSet(ApplicationTheme theme) =>
        SystemParameters.HighContrast || theme == ApplicationTheme.HighContrast ? "HighContrast"
        : theme == ApplicationTheme.Dark ? "Dark"
        : "Light";

    private void SwapTheme(ApplicationTheme theme)
    {
        var tokens = TokenSet(theme);
        SwapDictionary("Themes/Tokens.", tokens);
        SwapDictionary("Themes/Logo.", tokens == "HighContrast" ? tokens : "Color");
    }

    private static int RunCanaryCommand(string what)
    {
        var service = new Nirapotta.Core.Ipc.ServiceClient(ServerVerifier.IsGenuineService);
        // Off the UI thread: the pipe calls are async and this runs before any window exists.
        return what.ToLowerInvariant() switch
        {
            "on" => Task.Run(() => CanarySetup.TurnOnAsync(service, CancellationToken.None)).GetAwaiter().GetResult() is { Outcome: CanarySetup.Outcome.On, Count: > 0 } ? 0 : 1,
            "off" => Task.Run(() => CanarySetup.TurnOffAsync(service, CancellationToken.None)).GetAwaiter().GetResult() == CanarySetup.Outcome.Off ? 0 : 1,
            _ => 2,
        };
    }

    /// <summary>Brings the open window forward, or opens onboarding or the main window.</summary>
    public void ShowMain()
    {
        var open = Windows.OfType<Window>().FirstOrDefault(w => w is global::Nirapotta.App.MainWindow or OnboardingWindow);
        if (open is null)
        {
            open = Settings.NeedsOnboarding ? new OnboardingWindow() : new global::Nirapotta.App.MainWindow();
            open.Closed += (_, _) =>
            {
                if (!Windows.OfType<Window>().Any(w => w is global::Nirapotta.App.MainWindow or OnboardingWindow))
                {
                    _tray?.ShowHintOnce();
                }
            };
            open.Show();
        }
        if (open.WindowState == WindowState.Minimized)
        {
            open.WindowState = WindowState.Normal;
        }
        open.Activate();
    }

    private void ExitApp() => Shutdown();

    /// <summary>The watch runs only with consent; pop-ups follow the user's switch.</summary>
    private void UpdateSensorWatch()
    {
        if (Settings.MayScan && _sensors is null)
        {
            _sensors = new SensorWatcher(notices => Dispatcher.InvokeAsync(() =>
            {
                if (Settings.SensorPopups && Settings.MayScan)
                {
                    SensorToast.Enqueue(notices);
                }
            }));
            _sensors.Changed += (_, _) => SensorsChanged?.Invoke(this, EventArgs.Empty);
        }
        else if (!Settings.MayScan && _sensors is not null)
        {
            _sensors.Dispose();
            _sensors = null;
        }
    }

    private void RunSensorWatch(string seconds, string log)
    {
        if (!int.TryParse(seconds, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var s) || s is < 1 or > 3600)
        {
            Shutdown(2);
            return;
        }
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        SwapDictionary("Themes/Tokens.", "Light");
        ApplyPreferences(Settings);
        var path = System.IO.Path.GetFullPath(log);
        SensorToast.LogPath = path;
        void Write(string line) => System.IO.File.AppendAllText(path, line + Environment.NewLine);
        _sensors = new SensorWatcher(notices => Dispatcher.InvokeAsync(() =>
        {
            foreach (var n in notices)
            {
                Write($"notice\t{n.App}\t{(n.Started ? "started" : "stopped")}\t{string.Join(",", n.Sensors)}\t{n.Duration?.TotalSeconds:0}");
            }
            SensorToast.Enqueue(notices);
        }));
        _sensors.Started.ContinueWith(_ => Dispatcher.InvokeAsync(() => Write("ready")), TaskScheduler.Default);
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(s) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            Shutdown(0);
        };
        timer.Start();
    }

    /// <summary>Today's list as the card shows it, one line per program, for tests/Test-DataUse.ps1.</summary>
    private static int RunDataList(string file)
    {
        var reading = DataReader.ReadAsync(Core.Network.DataPeriod.Today).GetAwaiter().GetResult();
        var drives = DataReader.Drives();
        var lines = Core.Network.DataUse.PerApp(reading.Samples).Select(a =>
        {
            var (name, path) = Core.Network.DataUse.Name(a.Id, drives);
            return $"app\t{name}\t{path}\t{a.Received}\t{a.Sent}\t{DataReader.Description(path)}";
        });
        System.IO.File.WriteAllLines(System.IO.Path.GetFullPath(file), [$"outcome\t{reading.Outcome}", .. lines]);
        return 0;
    }

    /// <summary>Opens the full privacy policy in the default browser.</summary>
    public static void OpenPrivacyPolicy()
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(PrivacyPolicy.Url) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // No browser registered.
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _tray?.Dispose();
        _sensors?.Dispose();
        _showWait?.Unregister(null);
        _showRequest?.Dispose();
        if (_instance is not null)
        {
            try
            {
                _instance.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not the owner (second instance shutting down).
            }
            _instance.Dispose();
        }
        base.OnExit(e);
    }

    /// <summary>Saves the settings and applies language and simple mode immediately.</summary>
    public void UpdateSettings(UserSettings settings)
    {
        Settings = settings;
        SettingsStore.Save(SettingsStore.DefaultPath, settings);
        ApplyPreferences(settings);
        UpdateSensorWatch();
    }

    public void ApplyPreferences(UserSettings settings)
    {
        SwapDictionary("Themes/Strings.", settings.Language == UserSettings.English ? "en" : "bn");
        Resources["BaseFontSize"] = settings.SimpleMode ? 17d : 14d;
    }

    /// <summary>Shows <paramref name="next"/> before closing <paramref name="current"/>.</summary>
    public static void SwitchWindow(Window current, Window next)
    {
        next.Closed += (_, _) =>
        {
            if (!Current.Windows.OfType<Window>().Any(w => w is global::Nirapotta.App.MainWindow or OnboardingWindow))
            {
                Current._tray?.ShowHintOnce();
            }
        };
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
        // A contrast theme's colours are read when the file loads: switching from one contrast
        // theme to another keeps the file name, so reload it anyway.
        else if (current.Source!.OriginalString != next.Source.OriginalString || variant == "HighContrast")
        {
            dictionaries[dictionaries.IndexOf(current)] = next;
        }
    }
}
