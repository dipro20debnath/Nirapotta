using System.Windows;
using System.Windows.Threading;
using Nirapotta.Core.Network;

namespace Nirapotta.App;

/// <summary>Decision 047: the "internet data by program" card.</summary>
public partial class MainWindow
{
    /// <summary>Windows itself brought its count up to date within a minute in our test, so looking more often shows nothing new.</summary>
    private static readonly TimeSpan DataInterval = TimeSpan.FromSeconds(60);

    private const int DataRowsShown = 8;

    /// <summary>One program: its name, total, what it received and sent, and its share of the largest.</summary>
    public sealed record DataRow(string App, string? Path, string Total, string Detail, string News, Visibility NewsVisibility, double Share)
    {
        /// <summary>What Narrator reads for the row: WPF names a list item by its ToString.</summary>
        public override string ToString() => $"{App}: {Total}. {Detail}. {News}".TrimEnd(' ', '.');
    }

    private DispatcherTimer? _dataTimer;
    private DataPeriod _dataPeriod = DataPeriod.Today;
    private bool _dataAll;
    private int _dataLook;
    private (DataPeriod Period, DateTimeOffset From, IReadOnlyList<AppData> Apps)? _dataBefore;

    private void StartDataCard()
    {
        // Program names are personal: the list needs the same consent as a scan.
        if (!App.Current.Settings.MayScan)
        {
            DataHeader.Visibility = DataCard.Visibility = Visibility.Collapsed;
            return;
        }
        _dataTimer = new DispatcherTimer { Interval = DataInterval };
        _dataTimer.Tick += async (_, _) =>
        {
            if (IsVisible && WindowState != WindowState.Minimized)
            {
                await RefreshDataAsync();
            }
        };
        Closed += (_, _) => _dataTimer.Stop();
        Loaded += async (_, _) =>
        {
            _dataTimer.Start();
            await RefreshDataAsync();
        };
    }

    private async void OnDataPeriod(object sender, RoutedEventArgs e)
    {
        var period = DataWeek.IsChecked == true ? DataPeriod.Week : DataMonth.IsChecked == true ? DataPeriod.Month : DataPeriod.Today;
        if (_dataTimer is null || period == _dataPeriod)
        {
            return;
        }
        _dataPeriod = period;
        _barsSeen = false; // another picture, drawn anew
        await RefreshDataAsync();
        LiveRegions.Announce(DataStatus);
    }

    private async void OnDataAll(object sender, RoutedEventArgs e)
    {
        _dataAll = !_dataAll;
        await RefreshDataAsync();
    }

    private async Task RefreshDataAsync()
    {
        var look = ++_dataLook;
        var period = _dataPeriod;
        var reading = await DataReader.ReadAsync(period);
        var apps = DataUse.PerApp(reading.Samples);
        var named = await Task.Run(() =>
        {
            var drives = DataReader.Drives();
            return apps.Take(_dataAll ? int.MaxValue : DataRowsShown).Select(a =>
            {
                var (name, path) = DataUse.Name(a.Id, drives);
                return (App: a, Name: name, Path: path, Says: DataReader.Description(path));
            }).ToList();
        });
        if (look != _dataLook)
        {
            return; // another period was chosen meanwhile
        }

        if (reading.Outcome is DataReader.Outcome.Unsupported or DataReader.Outcome.Failed)
        {
            DataStatus.Text = S(reading.Outcome == DataReader.Outcome.Unsupported ? "Data_Unsupported" : "Data_Failed");
            DataNetworks.Visibility = DataAllButton.Visibility = Visibility.Collapsed;
            DataList.ItemsSource = null;
            _dataBefore = null;
            if (reading.Outcome == DataReader.Outcome.Unsupported)
            {
                _dataTimer?.Stop();
            }
            return;
        }

        var culture = Culture;
        string Size(long bytes) => DataUse.Size(bytes, culture);
        var from = DataUse.Start(period, DateTimeOffset.Now, TimeZoneInfo.Local);
        var news = _dataBefore is { } b && b.Period == period && b.From == from ? DataUse.Since(b.Apps, apps) : new Dictionary<string, long>();
        _dataBefore = (period, from, apps);

        DataStatus.Text = apps.Count == 0
            ? S("Data_None")
            : string.Format(culture, S("Data_Total"), Size(apps.Sum(a => a.Total)), Size(apps.Sum(a => a.Received)), Size(apps.Sum(a => a.Sent)));
        DataNetworks.Text = string.Format(culture, S("Data_Networks"),
            Size(DataUse.On(reading.Samples, Connection.WiFi)), Size(DataUse.On(reading.Samples, Connection.Mobile)), Size(DataUse.On(reading.Samples, Connection.Other)))
            + (reading.Outcome == DataReader.Outcome.Partly ? " " + S("Data_Partly") : "");
        DataNetworks.Visibility = apps.Count == 0 && reading.Outcome == DataReader.Outcome.Ok ? Visibility.Collapsed : Visibility.Visible;

        var most = apps.Count > 0 ? apps[0].Total : 1;
        var twice = named.GroupBy(n => n.Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = named.Select(n =>
        {
            var title = n.App.Id.Length == 0 ? S("Data_Unnamed")
                : n.Says is { } says && !string.Equals(says, n.Name, StringComparison.OrdinalIgnoreCase) ? $"{says} ({System.IO.Path.GetFileName(n.Path)})"
                : n.Name;
            var detail = string.Format(culture, S("Data_Row"), Size(n.App.Received), Size(n.App.Sent));
            // Two programs of one name: say where each one is.
            if (n.Path is not null && twice.Contains(n.Name))
            {
                detail += " · " + System.IO.Path.GetDirectoryName(n.Path);
            }
            var more = news.TryGetValue(n.App.Id, out var m) ? string.Format(culture, S("Data_News"), Size(m)) : "";
            return new DataRow(title, n.Path, Size(n.App.Total), detail, more, more.Length > 0 ? Visibility.Visible : Visibility.Collapsed,
                Math.Max(0.004, (double)n.App.Total / most));
        }).ToList();
        // Unchanged rows stay as they are, so a screen reader in the list is not thrown out of it.
        if (DataList.ItemsSource is not List<DataRow> shown || !shown.SequenceEqual(rows))
        {
            _barsStill = _barsSeen;
            DataList.ItemsSource = rows;
        }

        var rest = apps.Skip(DataRowsShown).ToList();
        DataAllButton.Visibility = rest.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        DataAllButton.Content = _dataAll ? S("Data_Fewer") : string.Format(culture, S("Data_All"), rest.Count, Size(rest.Sum(a => a.Total)));
    }

    // Decision 051: the bars grow when the user first gets to them, and again for another period; the refresh each minute leaves them still.
    private bool _barsSeen;
    private bool _barsStill;

    private void OnBarLoaded(object sender, RoutedEventArgs e)
    {
        if (!_barsStill && sender is FrameworkElement { RenderTransform: System.Windows.Media.ScaleTransform length } bar)
        {
            Motion.WhenSeen(bar, () =>
            {
                _barsSeen = true;
                Motion.Grow(length);
            });
        }
    }

    private bool _listenOpen;

    private void OnDataListen(object sender, RoutedEventArgs e)
    {
        _listenOpen = !_listenOpen;
        Motion.Fold(DataListenBody, _listenOpen);
        if (_listenOpen)
        {
            LiveRegions.Announce(DataListenBody);
        }
    }

    private void OnDataSettings(object sender, RoutedEventArgs e) => OpenSettings("ms-settings:datausage");
}
