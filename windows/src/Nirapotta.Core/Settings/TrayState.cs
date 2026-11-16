using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nirapotta.Core.Settings;

/// <param name="LastAlertId">Highest alert id the tray has seen; null until the first poll, which only sets the baseline.</param>
/// <param name="HintShown">The "still running in the notification area" tip was shown once.</param>
public sealed record TrayState(long? LastAlertId = null, bool HintShown = false);

/// <summary>%LocalAppData%\Nirapotta\tray.json, written like settings.json.</summary>
public static class TrayStateStore
{
    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nirapotta", "tray.json");

    public static TrayState Load(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            return JsonSerializer.Deserialize(stream, TrayJson.Default.TrayState) ?? new TrayState();
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or JsonException or IOException)
        {
            return new TrayState();
        }
    }

    public static void Save(string path, TrayState state)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(state, TrayJson.Default.TrayState));
        File.Move(temp, path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(TrayState))]
internal sealed partial class TrayJson : JsonSerializerContext;
