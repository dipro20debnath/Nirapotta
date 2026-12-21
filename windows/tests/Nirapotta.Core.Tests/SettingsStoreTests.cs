using Nirapotta.Core.Settings;

namespace Nirapotta.Core.Tests;

public sealed class SettingsStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), $"nirapotta-settings-{Guid.NewGuid():N}");
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    [Fact]
    public void MissingFileGivesDefaultsThatNeedOnboarding()
    {
        var s = SettingsStore.Load(SettingsPath);
        Assert.Equal(UserSettings.Bangla, s.Language);
        Assert.True(s.NeedsOnboarding);
        Assert.False(s.MayScan);
    }

    [Fact]
    public void SettingsRoundTrip()
    {
        var consent = new ConsentRecord(true, PrivacyPolicy.Version, DateTimeOffset.UnixEpoch);
        var saved = new UserSettings(UserSettings.English, SimpleMode: true, OnboardingDone: true, consent);
        SettingsStore.Save(SettingsPath, saved);
        Assert.Equal(saved, SettingsStore.Load(SettingsPath));
        Assert.False(File.Exists(SettingsPath + ".tmp"));
    }

    [Fact]
    public void SensorPopUpsAreOnForSettingsSavedBeforeTheyExisted()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{"language":"en","onboardingDone":true}""");
        Assert.True(SettingsStore.Load(SettingsPath).SensorPopups);
        SettingsStore.Save(SettingsPath, new UserSettings(SensorPopups: false));
        Assert.False(SettingsStore.Load(SettingsPath).SensorPopups);
    }

    [Fact]
    public void CorruptFileFallsBackToDefaults()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, "{ not json");
        Assert.Equal(new UserSettings(), SettingsStore.Load(SettingsPath));
    }

    [Fact]
    public void UnknownLanguageFallsBackToBangla()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, """{"language":"fr","onboardingDone":true}""");
        Assert.Equal(UserSettings.Bangla, SettingsStore.Load(SettingsPath).Language);
    }

    [Fact]
    public void DeclinedConsentFinishesOnboardingButBlocksScanning()
    {
        var s = new UserSettings(OnboardingDone: true, Consent: new ConsentRecord(false, PrivacyPolicy.Version, DateTimeOffset.UnixEpoch));
        Assert.False(s.NeedsOnboarding);
        Assert.False(s.MayScan);
    }

    [Fact]
    public void ConsentToAnOlderPolicyMustBeAskedAgain()
    {
        var s = new UserSettings(OnboardingDone: true, Consent: new ConsentRecord(true, "2000-01-01", DateTimeOffset.UnixEpoch));
        Assert.True(s.NeedsOnboarding);
        Assert.False(s.MayScan);
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir))
        {
            Directory.Delete(_dir, recursive: true);
        }
    }

    [Fact]
    public void TrayStateRoundTripsAndDefaultsWhenMissingOrBroken()
    {
        var dir = Path.Combine(Path.GetTempPath(), "nirapotta-tray-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(dir, "tray.json");
        try
        {
            Assert.Equal(new TrayState(), TrayStateStore.Load(path));
            TrayStateStore.Save(path, new TrayState(42, true));
            Assert.Equal(new TrayState(42, true), TrayStateStore.Load(path));
            File.WriteAllText(path, "{not json");
            Assert.Null(TrayStateStore.Load(path).LastAlertId);
        }
        finally
        {
            if (Directory.Exists(dir))
            {
                Directory.Delete(dir, true);
            }
        }
    }
}
