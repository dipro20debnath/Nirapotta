using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Nirapotta.App;

/// <summary>
/// Starts the service's program with Windows' Administrator prompt for the removals the app may
/// not do with the user's own rights (decision 040): "--admin-quarantine path sha256",
/// "--admin-restore id", "--admin-delete id". The helper decides for itself what it may touch.
/// </summary>
internal static class AdminHelper
{
    public const string Quarantine = "--admin-quarantine";
    public const string Restore = "--admin-restore";
    public const string Delete = "--admin-delete";

    /// <summary>"--admin-stop pid started": one process the service flagged by its command line (decision 042).</summary>
    public const string Stop = "--admin-stop";

    /// <summary>"--admin-stop": the process had already exited.</summary>
    public const int StopGone = 11;

    /// <summary>The helper program is not installed next to the app.</summary>
    public const int Missing = -2;

    /// <summary>"No" at the Administrator prompt.</summary>
    public const int Cancelled = -1;

    /// <summary>10 + QuarantineOutcome (the same codes as the app's own --quarantine).</summary>
    public const int Outcome = 10;

    /// <summary>The service never flagged this file with this SHA-256.</summary>
    public const int NotFlagged = 20;

    /// <summary>The service did not answer, so the helper could not check.</summary>
    public const int NoService = 23;

    private static string HelperPath => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Service", "Nirapotta.Service.exe"));

    public static async Task<int> RunAsync(params string[] args)
    {
        var helper = HelperPath;
        if (!File.Exists(helper))
        {
            return Missing;
        }
        try
        {
            // Windows paths cannot contain quotes, and none of these ends in a backslash.
            using var p = Process.Start(new ProcessStartInfo(helper, string.Join(' ', args.Select(a => "\"" + a + "\"")))
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            });
            if (p is null)
            {
                return Missing;
            }
            await p.WaitForExitAsync();
            return p.ExitCode;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return Cancelled;
        }
    }
}
