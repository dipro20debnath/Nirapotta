using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using Nirapotta.Core.Sensors;
using Nirapotta.Core.Settings;

namespace Nirapotta.App;

/// <summary>
/// Decision 043: the pop-up for "Zoom is using the camera and microphone". One at a time, bottom
/// right above the taskbar; the next waits its turn. With Windows' animation effects off it simply
/// appears and disappears (docs/MOTION.md).
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1863", Justification = "Format strings come from the language dictionary and change when the language does; pop-ups are rare.")]
public sealed partial class SensorToast : Window
{
    // A burst (a meeting app turning on four devices, a scan of old records) is kept short.
    private const int MaxWaiting = 4;

    private static readonly Queue<SensorNotice> Waiting = new();
    private static SensorToast? _open;

    private readonly SensorNotice _notice;
    private readonly DispatcherTimer _hide;
    private bool _closing;

    /// <summary>For the "--sensor-watch" test mode: every pop-up's text is also written here.</summary>
    public static string? LogPath { get; set; }

    // 24×24 outlines, filled; even-odd so the lens and the pin's hole stay open.
    private static readonly Geometry CameraIcon = Outline("M4,7 H7 L9,5 H15 L17,7 H20 A2,2 0 0 1 22,9 V18 A2,2 0 0 1 20,20 H4 A2,2 0 0 1 2,18 V9 A2,2 0 0 1 4,7 Z M12,9.2 A3.8,3.8 0 1 0 12,16.8 A3.8,3.8 0 1 0 12,9.2 Z");
    private static readonly Geometry MicrophoneIcon = Outline("M12,2 A3.2,3.2 0 0 1 15.2,5.2 V11 A3.2,3.2 0 0 1 8.8,11 V5.2 A3.2,3.2 0 0 1 12,2 Z M5,10.5 H7 A5,5 0 0 0 17,10.5 H19 A7,7 0 0 1 13,17.4 V20 H16 V22 H8 V20 H11 V17.4 A7,7 0 0 1 5,10.5 Z");
    private static readonly Geometry LocationIcon = Outline("M12,2 A7,7 0 0 1 19,9 C19,14 12,22 12,22 C12,22 5,14 5,9 A7,7 0 0 1 12,2 Z M12,6.4 A2.6,2.6 0 1 0 12,11.6 A2.6,2.6 0 1 0 12,6.4 Z");

    private static Geometry Outline(string data)
    {
        var g = Geometry.Parse(data);
        if (g is PathGeometry p)
        {
            p.FillRule = FillRule.EvenOdd;
        }
        else if (g is StreamGeometry s)
        {
            s.FillRule = FillRule.EvenOdd;
        }
        g.Freeze();
        return g;
    }

    public static Geometry IconFor(Sensor sensor) => sensor switch
    {
        Sensor.Camera => CameraIcon,
        Sensor.Microphone => MicrophoneIcon,
        _ => LocationIcon,
    };

    /// <summary>Queues pop-ups for what changed; only camera and microphone pop up (location stays in the list).</summary>
    public static void Enqueue(IEnumerable<SensorNotice> notices)
    {
        foreach (var notice in notices)
        {
            if (SensorUsage.ForPopup(notice) is not { } shown)
            {
                continue;
            }
            Waiting.Enqueue(shown);
            while (Waiting.Count > MaxWaiting)
            {
                Waiting.Dequeue();
            }
        }
        ShowNext();
    }

    private static void ShowNext()
    {
        if (_open is not null || Waiting.Count == 0)
        {
            return;
        }
        _open = new SensorToast(Waiting.Dequeue());
        _open.Show();
    }

    private SensorToast(SensorNotice notice)
    {
        InitializeComponent();
        _notice = notice;
        var (app, what, state) = Describe(notice, S, Culture);
        AppText.Text = app;
        WhatText.Text = what;
        StateText.Text = state;
        Title = app;
        AutomationProperties.SetName(Card, $"{app}: {what}. {state}");
        DeviceIcon.Data = IconFor(notice.Sensors[0]);
        if (notice.Sensors.Count > 1)
        {
            ExtraIcon.Data = IconFor(notice.Sensors[1]);
            ExtraBadge.Visibility = Visibility.Visible;
        }
        if (!notice.Started)
        {
            OffSlash.Visibility = Visibility.Visible;
            BadgeFill.Fill = (Brush)FindResource("TextMutedBrush");
            StateDot.Fill = (Brush)FindResource("TextMutedBrush");
        }
        _hide = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Waiting.Count > 0 ? 4 : 6) };
        _hide.Tick += (_, _) => Leave();
        Card.MouseEnter += (_, _) => _hide.Stop();
        Card.MouseLeave += (_, _) => _hide.Start();
        Loaded += OnLoaded;
        Closed += (_, _) =>
        {
            _hide.Stop();
            _open = null;
            ShowNext();
        };
        Log(app, what, state);
    }

    private static string S(string key) => Application.Current.TryFindResource(key) as string ?? key;

    private static CultureInfo Culture =>
        App.Current.Settings.Language == UserSettings.English ? CultureInfo.GetCultureInfo("en-US") : CultureInfo.GetCultureInfo("bn-BD");

    /// <summary>"Zoom" / "is using the camera and microphone" / "In use now · 10:32".</summary>
    public static (string App, string What, string State) Describe(SensorNotice notice, Func<string, string> s, CultureInfo culture)
    {
        var devices = Devices(notice.Sensors, s);
        var what = string.Format(culture, s(notice.Started ? "Sensor_Started" : "Sensor_Stopped"), devices);
        var at = notice.At.ToLocalTime().ToString("t", culture);
        var state = notice.Started
            ? $"{s("Sensor_InUse")} · {at}"
            : notice.Duration is { } d
                ? $"{s("Sensor_Off")} · {string.Format(culture, s("Sensor_WasOnFor"), Duration(d, s, culture))}"
                : $"{s("Sensor_Off")} · {at}";
        return (notice.App, what, state);
    }

    /// <summary>"camera", "camera and microphone", "camera, microphone and location".</summary>
    public static string Devices(IReadOnlyList<Sensor> sensors, Func<string, string> s)
    {
        var names = sensors.Select(x => s("Sensor_" + x)).ToList();
        return names.Count switch
        {
            0 => "",
            1 => names[0],
            _ => string.Join(", ", names[..^1]) + s("Sensor_And") + names[^1],
        };
    }

    public static string Duration(TimeSpan d, Func<string, string> s, CultureInfo culture) =>
        d < TimeSpan.FromMinutes(1) ? s("Sensor_Dur_Under")
        : d < TimeSpan.FromHours(1) ? string.Format(culture, s("Sensor_Dur_Min"), (int)d.TotalMinutes)
        : string.Format(culture, s("Sensor_Dur_HourMin"), (int)d.TotalHours, d.Minutes);

    private static void Log(string app, string what, string state)
    {
        if (LogPath is null)
        {
            return;
        }
        try
        {
            File.AppendAllText(LogPath, $"toast\t{app}\t{what}\t{state}{Environment.NewLine}");
        }
        catch (IOException)
        {
            // Test mode only.
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Never take the focus from what the user is typing, and stay out of Alt+Tab.
        var hwnd = new WindowInteropHelper(this).Handle;
        var style = GetWindowLongPtr(hwnd, GwlExStyle);
        _ = SetWindowLongPtr(hwnd, GwlExStyle, style | WsExNoActivate | WsExToolWindow);
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var area = SystemParameters.WorkArea;
        Left = area.Right - ActualWidth - 4;
        Top = area.Bottom - ActualHeight - 4;
        Animate();
        LiveRegions.Announce(Card);
        _hide.Start();
    }

    private static TimeSpan Ms(double ms) => TimeSpan.FromMilliseconds(ms);

    private double Medium => TryFindResource("MotionMediumMs") is double d ? d : 300;

    private void Animate()
    {
        if (!SystemParameters.ClientAreaAnimation)
        {
            return; // "Animation effects" off: no slide, bounce or rings.
        }
        var decelerate = new CubicEase { EasingMode = EasingMode.EaseOut };
        BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Ms(Medium)) { EasingFunction = decelerate });
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(28, 0, Ms(Medium)) { EasingFunction = decelerate });

        // The badge pops in with one soft bounce, then bobs gently three times.
        var pop = new DoubleAnimation(0.3, 1, Ms(650)) { EasingFunction = new ElasticEase { Oscillations = 1, Springiness = 4, EasingMode = EasingMode.EaseOut } };
        BadgeScale.BeginAnimation(ScaleTransform.ScaleXProperty, pop);
        BadgeScale.BeginAnimation(ScaleTransform.ScaleYProperty, pop);
        var bob = new DoubleAnimation(0, -3, Ms(500))
        {
            BeginTime = Ms(700),
            AutoReverse = true,
            RepeatBehavior = new RepeatBehavior(3),
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut },
        };
        BadgeBob.BeginAnimation(TranslateTransform.YProperty, bob);

        if (!_notice.Started)
        {
            return; // Turned off: no rings.
        }
        // "On air": three rings spread out and fade, one after another, twice.
        Ellipse[] rings = [Ring1, Ring2, Ring3];
        for (var i = 0; i < rings.Length; i++)
        {
            var begin = Ms(250 + i * 500);
            var grow = new DoubleAnimation(1, 1.55, Ms(1500)) { BeginTime = begin, RepeatBehavior = new RepeatBehavior(2), EasingFunction = decelerate };
            var fade = new DoubleAnimation(0.55, 0, Ms(1500)) { BeginTime = begin, RepeatBehavior = new RepeatBehavior(2) };
            var scale = (ScaleTransform)rings[i].RenderTransform;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, grow);
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
            rings[i].BeginAnimation(OpacityProperty, fade);
        }
    }

    private void Leave()
    {
        if (_closing)
        {
            return;
        }
        _closing = true;
        _hide.Stop();
        if (!SystemParameters.ClientAreaAnimation)
        {
            Close();
            return;
        }
        var fade = new DoubleAnimation(Opacity, 0, Ms(Medium * 0.7));
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
        Slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(0, 12, Ms(Medium * 0.7)));
    }

    private void OnCardClick(object sender, MouseButtonEventArgs e)
    {
        App.Current.ShowMain();
        Leave();
    }

    private void OnClose(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        Leave();
    }

    private const int GwlExStyle = -20;
    private const nint WsExNoActivate = 0x08000000;
    private const nint WsExToolWindow = 0x00000080;

    [LibraryImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static partial nint GetWindowLongPtr(nint hwnd, int index);

    [LibraryImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
    private static partial nint SetWindowLongPtr(nint hwnd, int index, nint value);
}
