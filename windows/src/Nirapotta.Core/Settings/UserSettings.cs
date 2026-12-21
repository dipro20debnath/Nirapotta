using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nirapotta.Core.Settings;

public static class PrivacyPolicy
{
    /// <summary>
    /// Version of docs/PRIVACY_POLICY.md the user agreed to. Bump it when the policy
    /// changes in a way users must re-confirm; the app then asks for consent again.
    /// </summary>
    public const string Version = "2026-12-15";

    /// <summary>The full policy; HEAD follows the repository's default branch.</summary>
    public const string Url = "https://github.com/dipro20debnath/Nirapotta/blob/HEAD/docs/PRIVACY_POLICY.md";
}

/// <param name="Granted">True for "সম্মত", false for "না".</param>
/// <param name="PolicyVersion">The <see cref="PrivacyPolicy.Version"/> shown when the user chose.</param>
public sealed record ConsentRecord(bool Granted, string PolicyVersion, DateTimeOffset At);

public sealed record UserSettings(
    string Language = UserSettings.Bangla,
    bool SimpleMode = false,
    bool OnboardingDone = false,
    ConsentRecord? Consent = null,
    bool SensorPopups = true)
{
    public const string Bangla = "bn";
    public const string English = "en";

    /// <summary>Scanning is allowed only with consent to the current policy version.</summary>
    public bool MayScan => Consent is { Granted: true } c && c.PolicyVersion == PrivacyPolicy.Version;

    /// <summary>Onboarding must run again when it never finished or the policy changed since the user chose.</summary>
    public bool NeedsOnboarding => !OnboardingDone || Consent is null || Consent.PolicyVersion != PrivacyPolicy.Version;
}

/// <summary>
/// Per-user settings at %LocalAppData%\Nirapotta\settings.json. Written atomically
/// (temp file, then replace) so a crash never leaves a half-written file.
/// </summary>
public static class SettingsStore
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nirapotta", "settings.json");

    /// <summary>Missing or unreadable settings fall back to defaults, which re-runs onboarding.</summary>
    public static UserSettings Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            var settings = JsonSerializer.Deserialize(stream, SettingsJson.Default.UserSettings) ?? new UserSettings();
            return settings.Language is UserSettings.Bangla or UserSettings.English ? settings : settings with { Language = UserSettings.Bangla };
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException)
        {
            return new UserSettings();
        }
    }

    public static void Save(string path, UserSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(settings, SettingsJson.Default.UserSettings));
        File.Move(temp, path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(UserSettings))]
internal sealed partial class SettingsJson : JsonSerializerContext;
