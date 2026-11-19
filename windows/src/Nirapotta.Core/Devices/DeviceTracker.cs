using System.Text.Json;
using System.Text.RegularExpressions;
using Nirapotta.Core.Events;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Devices;

public enum DeviceKind
{
    Keyboard,
    Storage,
    Network,
}

/// <param name="InstanceId">The Windows device instance id (PNPDeviceID), e.g. HID\VID_046D&amp;PID_C52B&amp;MI_00\7&amp;…</param>
public sealed record DeviceInfo(DeviceKind Kind, string InstanceId, string Name);

/// <summary>
/// Notices devices that were never connected before: a new keyboard (a "USB stick" that types
/// commands, like a Rubber Ducky, shows up as one), a new USB drive or network adapter, and a
/// keyboard arriving together with a drive or network adapter (Bash Bunny, O.MG-style cables).
/// The first look only remembers what is there. Pure, with an explicit clock, so it is tested
/// without hardware; the service feeds it WMI snapshots (DeviceMonitor).
/// </summary>
public sealed partial class DeviceTracker
{
    /// <summary>A keyboard and a drive or network adapter this close together count as one device.</summary>
    public static readonly TimeSpan ComboWindow = TimeSpan.FromSeconds(60);

    /// <summary>The remembered list stops growing here (a PC rarely sees that many).</summary>
    public const int MaxKnown = 2000;

    private readonly HashSet<string> _known;
    private readonly List<(DeviceInfo Device, DateTimeOffset Time)> _recent = [];

    /// <param name="known">Saved keys from <see cref="Save"/>; null on the very first run.</param>
    public DeviceTracker(IEnumerable<string>? known)
    {
        _known = new HashSet<string>(known ?? [], StringComparer.OrdinalIgnoreCase);
        HasBaseline = known is not null;
    }

    public bool HasBaseline { get; private set; }

    public int KnownCount => _known.Count;

    public IReadOnlyList<Alert> Observe(IEnumerable<DeviceInfo> present, DateTimeOffset now)
    {
        var alerts = new List<Alert>();
        if (!HasBaseline)
        {
            foreach (var d in present)
            {
                _known.Add(Key(d));
            }
            HasBaseline = true;
            return alerts;
        }

        _recent.RemoveAll(r => now - r.Time > ComboWindow);
        foreach (var d in present)
        {
            if (_known.Count >= MaxKnown || !_known.Add(Key(d)))
            {
                continue;
            }
            var (kind, severity) = d.Kind switch
            {
                DeviceKind.Keyboard => ("usb-keyboard", Severity.High),
                DeviceKind.Storage => ("usb-storage", Severity.Medium),
                _ => ("usb-network", Severity.Medium),
            };
            alerts.Add(new Alert(kind, severity, now, Facts(("name", d.Name), ("id", Identity(d)))));

            var partner = _recent.FirstOrDefault(r => (r.Device.Kind == DeviceKind.Keyboard) != (d.Kind == DeviceKind.Keyboard)).Device;
            if (partner is not null)
            {
                var (keyboard, other) = d.Kind == DeviceKind.Keyboard ? (d, partner) : (partner, d);
                alerts.Add(new Alert("usb-combo", Severity.High, now, Facts(("name", keyboard.Name), ("other", other.Name), ("id", Identity(keyboard)))));
            }
            _recent.Add((d, now));
        }
        return alerts;
    }

    /// <summary>What to persist between service starts: a JSON array of keys.</summary>
    public string Save() => JsonSerializer.Serialize(_known.Order(StringComparer.Ordinal).ToArray(), DeviceJson.Default.StringArray);

    public static IReadOnlyList<string>? Load(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return null;
        }
        try
        {
            return JsonSerializer.Deserialize(json, DeviceJson.Default.StringArray);
        }
        catch (JsonException)
        {
            return null; // unreadable: start a new baseline rather than alert on everything
        }
    }

    public static string Key(DeviceInfo d) => $"{d.Kind}|{Identity(d)}";

    /// <summary>
    /// Keyboards and network adapters by maker and product number (VID/PID): the same keyboard
    /// in another USB port gets a new instance id. Drives by their full id, which carries the
    /// serial number. Without a VID (built-in PS/2 keyboard), the id without its last part.
    /// </summary>
    public static string Identity(DeviceInfo d)
    {
        var id = d.InstanceId.ToUpperInvariant();
        if (d.Kind == DeviceKind.Storage)
        {
            return id;
        }
        var m = VidPid().Match(id);
        if (m.Success)
        {
            return $"VID_{m.Groups["vid"].Value}&PID_{m.Groups["pid"].Value}";
        }
        var slash = id.LastIndexOf('\\');
        return slash > 0 ? id[..slash] : id;
    }

    // USB: VID_046D&PID_C52B. Bluetooth: VID&0002046D_PID&B342 (the 0001/0002 says who assigned the VID).
    [GeneratedRegex(@"VID[_&](?:000[12])?(?<vid>[0-9A-F]{4})[^\\]*?PID[_&](?<pid>[0-9A-F]{4})", RegexOptions.CultureInvariant)]
    private static partial Regex VidPid();

    private static Dictionary<string, string> Facts(params (string Key, string Value)[] facts) =>
        facts.ToDictionary(f => f.Key, f => f.Value, StringComparer.Ordinal);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string[]))]
internal sealed partial class DeviceJson : System.Text.Json.Serialization.JsonSerializerContext;
