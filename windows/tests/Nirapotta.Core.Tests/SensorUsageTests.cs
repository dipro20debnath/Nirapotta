using Nirapotta.Core.Sensors;
using Xunit;

namespace Nirapotta.Core.Tests;

/// <summary>Decision 043: who is using the camera, microphone or location, from Windows' own records.</summary>
public class SensorUsageTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);
    private const string Zoom = @"C:#Program Files#Zoom#bin#Zoom.exe";

    private static long Ft(DateTimeOffset t) => t.ToFileTime();

    private static SensorUse Use(Sensor sensor, string key, DateTimeOffset start, DateTimeOffset? stop, bool packaged = false) =>
        SensorUsage.From(new SensorRecord(sensor, key, packaged, Ft(start), stop is { } s ? Ft(s) : 0))!;

    [Fact]
    public void DesktopProgramsAndStoreAppsGetReadableNames()
    {
        Assert.Equal(("Zoom", @"C:\Program Files\Zoom\bin\Zoom.exe"), SensorUsage.Name(Zoom, packaged: false));
        Assert.Equal(("WhatsAppDesktop", null), SensorUsage.Name("5319275A.WhatsAppDesktop_cv1g1gvanyjgm", packaged: true));
        Assert.Equal(("WindowsCamera", null), SensorUsage.Name("Microsoft.WindowsCamera_8wekyb3d8bbwe", packaged: true));
        Assert.Equal(("odd", null), SensorUsage.Name("odd", packaged: true));
    }

    [Fact]
    public void AStopOfZeroMeansInUseNow()
    {
        var u = Use(Sensor.Camera, Zoom, T0, null);
        Assert.True(u.Active);
        Assert.Null(u.Duration);
        var done = Use(Sensor.Camera, Zoom, T0, T0.AddMinutes(27));
        Assert.False(done.Active);
        Assert.Equal(TimeSpan.FromMinutes(27), done.Duration);
    }

    [Fact]
    public void NeverUsedIsNotAUse() =>
        Assert.Null(SensorUsage.From(new SensorRecord(Sensor.Microphone, Zoom, false, 0, 0)));

    [Fact]
    public void StartingAndStoppingAreNews()
    {
        var idle = Use(Sensor.Camera, Zoom, T0, T0.AddMinutes(1));
        var on = Use(Sensor.Camera, Zoom, T0.AddHours(1), null);
        var off = Use(Sensor.Camera, Zoom, T0.AddHours(1), T0.AddHours(1).AddMinutes(27));

        var started = Assert.Single(SensorUsage.Diff([idle], [on]));
        Assert.True(started.Started);
        var stopped = Assert.Single(SensorUsage.Diff([on], [off]));
        Assert.False(stopped.Started);
        Assert.Equal(TimeSpan.FromMinutes(27), stopped.Use.Duration);
        Assert.Empty(SensorUsage.Diff([off], [off]));
        Assert.Empty(SensorUsage.Diff([on], [on]));
    }

    [Fact]
    public void AUseShorterThanTheGapBetweenLooksIsOneNotice()
    {
        var before = Use(Sensor.Microphone, Zoom, T0, T0.AddMinutes(1));
        var blip = Use(Sensor.Microphone, Zoom, T0.AddHours(2), T0.AddHours(2).AddSeconds(2));
        var change = Assert.Single(SensorUsage.Diff([before], [blip]));
        Assert.False(change.Started);
        Assert.Equal(TimeSpan.FromSeconds(2), change.Use.Duration);
    }

    [Fact]
    public void AProgramUsingASensorForTheFirstTimeIsNews()
    {
        var change = Assert.Single(SensorUsage.Diff([], [Use(Sensor.Camera, Zoom, T0, null)]));
        Assert.True(change.Started);
    }

    [Fact]
    public void CameraAndMicrophoneTogetherAreOnePopUp()
    {
        var changes = SensorUsage.Diff([], [Use(Sensor.Microphone, Zoom, T0, null), Use(Sensor.Camera, Zoom, T0.AddMilliseconds(300), null)]);
        var notice = Assert.Single(SensorUsage.Notices(changes));
        Assert.Equal("Zoom", notice.App);
        Assert.True(notice.Started);
        Assert.Equal([Sensor.Camera, Sensor.Microphone], notice.Sensors);
    }

    [Fact]
    public void DifferentProgramsAreSeparatePopUps()
    {
        var changes = SensorUsage.Diff([], [
            Use(Sensor.Camera, Zoom, T0, null),
            Use(Sensor.Microphone, "5319275A.WhatsAppDesktop_cv1g1gvanyjgm", T0.AddSeconds(5), null, packaged: true),
        ]);
        var notices = SensorUsage.Notices(changes);
        Assert.Equal(["WhatsAppDesktop", "Zoom"], notices.Select(n => n.App));
    }

    [Fact]
    public void RecentPutsWhatIsOnNowFirst()
    {
        var uses = new[]
        {
            Use(Sensor.Camera, Zoom, T0.AddHours(-30), T0.AddHours(-29)),
            Use(Sensor.Microphone, Zoom, T0.AddDays(-10), T0.AddDays(-10).AddMinutes(5)),
            Use(Sensor.Location, "Microsoft.WindowsMaps_8wekyb3d8bbwe", T0.AddMinutes(-2), null, packaged: true),
        };
        var recent = SensorUsage.Recent(uses, T0, TimeSpan.FromDays(7));
        Assert.Equal(2, recent.Count);
        Assert.True(recent[0].Active);
        Assert.Equal(Sensor.Camera, recent[1].Sensor);
    }

    [Fact]
    public void ABrokenTimeDoesNotCrash() =>
        Assert.NotNull(SensorUsage.From(new SensorRecord(Sensor.Camera, Zoom, false, long.MaxValue, 0)));

    [Fact]
    public void OnlyCameraAndMicrophonePopUp()
    {
        var both = new SensorNotice("Zoom", null, true, [Sensor.Camera, Sensor.Location], T0, null);
        Assert.Equal([Sensor.Camera], SensorUsage.ForPopup(both)!.Sensors);
        Assert.Null(SensorUsage.ForPopup(both with { Sensors = [Sensor.Location] }));
    }
}
