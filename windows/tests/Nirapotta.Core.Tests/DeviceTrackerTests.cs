using Nirapotta.Core.Devices;
using Nirapotta.Core.Storage;

namespace Nirapotta.Core.Tests;

public class DeviceTrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 19, 10, 0, 0, TimeSpan.Zero);

    private static readonly DeviceInfo BuiltInKeyboard = new(DeviceKind.Keyboard, @"ACPI\PNP0303\4&1D401FB5&0", "Standard PS/2 Keyboard");
    private static readonly DeviceInfo Logitech = new(DeviceKind.Keyboard, @"HID\VID_046D&PID_C31C&MI_00\7&2A6B1F1&0&0000", "HID Keyboard Device");
    private static readonly DeviceInfo Stick = new(DeviceKind.Storage, @"USBSTOR\DISK&VEN_SANDISK&PROD_CRUZER_BLADE&REV_1.00\4C530001231106116054&0", "SanDisk Cruzer Blade USB Device");
    private static readonly DeviceInfo Ethernet = new(DeviceKind.Network, @"USB\VID_0B95&PID_1790\00249B123456", "ASIX AX88179 USB 3.0 to Gigabit Ethernet Adapter");

    private static DeviceTracker Baselined(params DeviceInfo[] present)
    {
        var t = new DeviceTracker(null);
        Assert.Empty(t.Observe(present, T0));
        return t;
    }

    [Fact]
    public void FirstLookOnlyRemembers()
    {
        var t = new DeviceTracker(null);
        Assert.Empty(t.Observe([BuiltInKeyboard, Logitech, Stick], T0));
        Assert.True(t.HasBaseline);
        Assert.Equal(3, t.KnownCount);
    }

    [Fact]
    public void ANewKeyboardIsHigh()
    {
        var t = Baselined(BuiltInKeyboard);

        var alert = Assert.Single(t.Observe([BuiltInKeyboard, Logitech], T0.AddMinutes(5)));

        Assert.Equal("usb-keyboard", alert.Kind);
        Assert.Equal(Severity.High, alert.Severity);
        Assert.Equal("HID Keyboard Device", alert.Facts["name"]);
        Assert.Equal("VID_046D&PID_C31C", alert.Facts["id"]);
    }

    [Fact]
    public void TheSameKeyboardInAnotherPortIsNotNew()
    {
        var t = Baselined(Logitech);
        var otherPort = Logitech with { InstanceId = @"HID\VID_046D&PID_C31C&MI_00\7&99FFE01&0&0000" };

        Assert.Empty(t.Observe([otherPort], T0.AddMinutes(1)));
    }

    [Fact]
    public void ADeviceIsReportedOnce()
    {
        var t = Baselined(BuiltInKeyboard);
        Assert.Single(t.Observe([Stick], T0.AddMinutes(1)));
        Assert.Empty(t.Observe([Stick], T0.AddMinutes(2)));
        Assert.Empty(t.Observe([], T0.AddMinutes(3)));
        Assert.Empty(t.Observe([Stick], T0.AddMinutes(4)));
    }

    [Fact]
    public void DrivesAndNetworkAdaptersAreMedium()
    {
        var t = Baselined(BuiltInKeyboard);

        var alerts = t.Observe([Stick], T0.AddMinutes(1)).Concat(t.Observe([Ethernet], T0.AddMinutes(10))).ToList();

        Assert.Equal(["usb-storage", "usb-network"], alerts.Select(a => a.Kind));
        Assert.All(alerts, a => Assert.Equal(Severity.Medium, a.Severity));
    }

    [Fact]
    public void AKeyboardArrivingWithADriveLooksLikeAnAttackStick()
    {
        var t = Baselined(BuiltInKeyboard);

        var alerts = t.Observe([Stick], T0.AddMinutes(1)).Concat(t.Observe([Logitech], T0.AddMinutes(1).AddSeconds(20))).ToList();

        Assert.Equal(["usb-storage", "usb-keyboard", "usb-combo"], alerts.Select(a => a.Kind));
        var combo = alerts[^1];
        Assert.Equal(Severity.High, combo.Severity);
        Assert.Equal("HID Keyboard Device", combo.Facts["name"]);
        Assert.Equal("SanDisk Cruzer Blade USB Device", combo.Facts["other"]);
    }

    [Fact]
    public void BothInOneSnapshotAlsoCount()
    {
        var t = Baselined(BuiltInKeyboard);
        Assert.Contains(t.Observe([Ethernet, Logitech], T0.AddMinutes(1)), a => a.Kind == "usb-combo");
    }

    [Fact]
    public void FarApartIsNoCombo()
    {
        var t = Baselined(BuiltInKeyboard);
        t.Observe([Stick], T0.AddMinutes(1));

        var alerts = t.Observe([Logitech], T0.AddMinutes(1) + DeviceTracker.ComboWindow + TimeSpan.FromSeconds(1));

        Assert.Equal("usb-keyboard", Assert.Single(alerts).Kind);
    }

    [Fact]
    public void SavedListSurvivesARestart()
    {
        var t = Baselined(BuiltInKeyboard, Stick);
        var again = new DeviceTracker(DeviceTracker.Load(t.Save()));

        Assert.True(again.HasBaseline);
        Assert.Empty(again.Observe([BuiltInKeyboard, Stick], T0.AddDays(1)));
        Assert.Single(again.Observe([BuiltInKeyboard, Stick, Logitech], T0.AddDays(1)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    public void AnUnreadableListStartsANewBaseline(string? saved) => Assert.Null(DeviceTracker.Load(saved));

    [Theory]
    [InlineData(DeviceKind.Keyboard, @"HID\VID_046D&PID_C52B&MI_00&COL01\8&1234&0&0000", "VID_046D&PID_C52B")]
    [InlineData(DeviceKind.Keyboard, @"HID\{00001124-0000-1000-8000-00805F9B34FB}_VID&0002046D_PID&B342&COL01\9&ABC&0&0000", "VID_046D&PID_B342")]
    [InlineData(DeviceKind.Keyboard, @"ACPI\PNP0303\4&1D401FB5&0", @"ACPI\PNP0303")]
    [InlineData(DeviceKind.Network, @"USB\VID_0B95&PID_1790\00249B123456", "VID_0B95&PID_1790")]
    [InlineData(DeviceKind.Storage, @"USBSTOR\Disk&Ven_SanDisk\4C53&0", @"USBSTOR\DISK&VEN_SANDISK\4C53&0")]
    public void IdentityIgnoresThePort(DeviceKind kind, string instanceId, string identity) =>
        Assert.Equal(identity, DeviceTracker.Identity(new DeviceInfo(kind, instanceId, "x")));
}
