using System.Windows;
using System.Windows.Media;
using Nirapotta.Core.Sensors;

namespace Nirapotta.App;

/// <summary>Decision 043: the "camera, microphone and location" card.</summary>
public partial class MainWindow
{
    private static readonly TimeSpan SensorWindow = TimeSpan.FromDays(7);

    /// <summary>One row: a program and what it used (now, or when and for how long).</summary>
    public sealed record SensorRow(string App, string? Path, string Detail, Geometry Icon, Brush Badge)
    {
        /// <summary>What Narrator reads for the row: WPF names a list item by its ToString.</summary>
        public override string ToString() => $"{App}: {Detail}";
    }

    private void StartSensorCard()
    {
        SensorPopupToggle.IsChecked = App.Current.Settings.SensorPopups;
        App.Current.SensorsChanged += OnSensorsChanged;
        Closed += (_, _) => App.Current.SensorsChanged -= OnSensorsChanged;
        RefreshSensors();
    }

    private void OnSensorsChanged(object? sender, EventArgs e) => Dispatcher.InvokeAsync(RefreshSensors);

    private void RefreshSensors()
    {
        var culture = Culture;
        var uses = App.Current.Sensors?.Current ?? [];
        var recent = SensorUsage.Recent(uses, DateTimeOffset.UtcNow, SensorWindow);
        var on = (Brush)FindResource("PrimaryBrush");
        var off = (Brush)FindResource("TextMutedBrush");

        // In use now: one row per program, with all its devices ("Zoom · camera and microphone · since 10:32").
        var now = recent.Where(u => u.Active)
            .GroupBy(u => (u.App, u.Path))
            .Select(g =>
            {
                var sensors = g.Select(u => u.Sensor).Distinct().Order().ToList();
                var since = g.Min(u => u.Start).ToLocalTime().ToString("t", culture);
                var detail = string.Format(culture, S("Sensor_Row_Active"), SensorToast.Devices(sensors, S), since);
                return new SensorRow(g.Key.App, g.Key.Path, detail, SensorToast.IconFor(sensors[0]), on);
            })
            .ToList();

        var done = recent.Where(u => !u.Active)
            .Take(12)
            .Select(u =>
            {
                var when = u.Stop!.Value.ToLocalTime().ToString("d MMM, t", culture);
                var length = u.Duration is { } d ? SensorToast.Duration(d, S, culture) : "";
                var detail = string.Format(culture, S("Sensor_Row_Done"), S("Sensor_" + u.Sensor), when, length).TrimEnd(' ', '·');
                return new SensorRow(u.App, u.Path, detail, SensorToast.IconFor(u.Sensor), off);
            })
            .ToList();

        SensorNow.ItemsSource = now;
        SensorRecent.ItemsSource = done;
        SensorNoneNow.Visibility = now.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        SensorNoneRecent.Visibility = done.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void OnSensorPopupsToggled(object sender, RoutedEventArgs e) =>
        App.Current.UpdateSettings(App.Current.Settings with { SensorPopups = SensorPopupToggle.IsChecked == true });

    private void OnMythToggle(object sender, RoutedEventArgs e)
    {
        MythPanel.Visibility = MythPanel.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
        if (MythPanel.Visibility == Visibility.Visible)
        {
            LiveRegions.Announce(MythShort);
        }
    }

    private void OnSensorSettings(object sender, RoutedEventArgs e) => OpenSettings("ms-settings:privacy-webcam");

    private static void OpenSettings(string page)
    {
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(page) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Settings app missing (Windows Server Core): nothing to open.
        }
    }
}
