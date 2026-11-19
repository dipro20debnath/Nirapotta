using System.IO;
using Nirapotta.Core.Canary;
using Nirapotta.Core.Ipc;

namespace Nirapotta.App;

/// <summary>
/// Turns the ransomware early warning on and off for the signed-in user: the app writes the
/// decoys with the user's own rights (so no system process writes into people's folders), then
/// asks the service to watch them. "On" simply means the decoys exist.
/// </summary>
internal static class CanarySetup
{
    public enum Outcome
    {
        On,
        Off,
        ServiceDown,
        Blocked,
    }

    /// <summary>Documents, Pictures and Desktop, wherever they are (OneDrive moves them).</summary>
    public static string[] Folders =>
    [
        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
        Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
    ];

    public static int Placed => CanaryFiles.Existing(Folders).Count;

    public static async Task<(Outcome Outcome, int Count, string? Error)> TurnOnAsync(ServiceClient service, CancellationToken ct)
    {
        IReadOnlyList<string> placed;
        try
        {
            placed = CanaryFiles.Place(Folders, Environment.GetEnvironmentVariable("OneDrive"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // Typically Controlled folder access refusing an app it does not know.
            TryRemove(CanaryFiles.Existing(Folders));
            return (Outcome.Blocked, 0, ex.Message);
        }
        var watched = await service.TryAddCanariesAsync(placed, ct).ConfigureAwait(false);
        if (watched is null)
        {
            TryRemove(placed); // an unwatched decoy would only confuse
            return (Outcome.ServiceDown, 0, null);
        }
        return (Outcome.On, watched.Count, null);
    }

    public static async Task<Outcome> TurnOffAsync(ServiceClient service, CancellationToken ct)
    {
        var existing = CanaryFiles.Existing(Folders);
        // The service must stop watching first, or deleting them would raise the alarm.
        if (!await service.TryRemoveCanariesAsync(existing, ct).ConfigureAwait(false))
        {
            return Outcome.ServiceDown;
        }
        try
        {
            CanaryFiles.Remove(existing);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return Outcome.Blocked;
        }
        return Outcome.Off;
    }

    /// <summary>At app start: decoys from before (e.g. the service's data was reset) are watched again.</summary>
    public static async Task<int> ResyncAsync(ServiceClient service, CancellationToken ct)
    {
        var existing = CanaryFiles.Existing(Folders);
        if (existing.Count == 0)
        {
            return 0;
        }
        return (await service.TryAddCanariesAsync(existing, ct).ConfigureAwait(false))?.Count ?? 0;
    }

    private static void TryRemove(IReadOnlyList<string> paths)
    {
        try
        {
            CanaryFiles.Remove(paths);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            // left as they are; they hold only an explanation
        }
    }
}
