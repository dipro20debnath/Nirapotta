using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using Nirapotta.App;
using Nirapotta.Core.Ipc;
using Nirapotta.Core.Quarantine;

namespace Nirapotta.Service;

/// <summary>
/// "Stop and quarantine" with Administrator permission (decision 040). The app starts this program
/// with Windows' Administrator prompt when Windows refused its own attempt (a program running as
/// Administrator, or a file in Program Files that only Administrators may delete):
/// <code>
///   Nirapotta.Service.exe --admin-quarantine &lt;path&gt; &lt;sha256&gt;
///   Nirapotta.Service.exe --admin-restore &lt;id&gt;
///   Nirapotta.Service.exe --admin-delete &lt;id&gt;
///   Nirapotta.Service.exe --admin-stop &lt;pid&gt; &lt;start time&gt;   (decision 042)
/// </code>
/// The rules that keep it from being turned against the computer:
/// <list type="bullet">
/// <item>Only a file the service itself flagged, with that exact path and SHA-256 (asked over the
/// pipe, from the genuine service), and never in the Windows folder.</item>
/// <item>The file is opened once, by handle, without following a link at its name; where the
/// handle really points is checked against the path, the content is hashed through that handle,
/// and the delete goes through it too. A folder swapped for a link meanwhile changes nothing.</item>
/// <item>Restore creates a new file (never overwrites, never creates folders), checks where it
/// really is before writing a byte, and does not start it.</item>
/// <item>"--admin-stop" ends one process the service flagged by its command line, matched by id,
/// start time and program together, so a reused process id is never ended.</item>
/// <item>The quarantine is %ProgramData%\Nirapotta\Quarantine, which only SYSTEM and
/// Administrators can read; the app lists it through the service, without the keys.</item>
/// </list>
/// Exit codes: 0 done; 10 + <see cref="QuarantineOutcome"/>; <see cref="NotFlagged"/>;
/// <see cref="NoService"/>; <see cref="BadArguments"/>; <see cref="NotElevated"/>.
/// </summary>
internal static partial class AdminRemoval
{
    public const string Prefix = "--admin-";
    public const int BadArguments = 2;
    public const int NotFlagged = 20;
    public const int NoService = 23;
    public const int NotElevated = 64;

    /// <summary>"--admin-stop": the process has already exited.</summary>
    public const int Gone = 11;

    /// <summary>"--admin-stop": even with Administrator permission Windows refused (a protected process).</summary>
    public const int Refused = 13;

    public static string Folder(string dataDir) => Path.Combine(dataDir, "Quarantine");

    public static async Task<int> RunAsync(string[] args, TextWriter output)
    {
        using (var identity = WindowsIdentity.GetCurrent())
        {
            if (!new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
            {
                output.WriteLine("Run as administrator (the app asks Windows for permission).");
                return NotElevated;
            }
        }
        if (args is ["--admin-stop", var pidText, var startedText])
        {
            return await StopAsync(pidText, startedText, output).ConfigureAwait(false);
        }
        var store = new QuarantineStore(Folder(DataDirectory.EnsureCreated()));
        QuarantineOutcome outcome;
        switch (args)
        {
            case ["--admin-quarantine", var path, var sha]:
                if (!QuarantineStore.MayQuarantine(path, sha))
                {
                    outcome = QuarantineOutcome.NotAllowed;
                    break;
                }
                var (reached, rule) = await FlaggedByAsync(path, sha).ConfigureAwait(false);
                if (!reached)
                {
                    output.WriteLine("The Nirapotta service did not answer; nothing was changed.");
                    return NoService;
                }
                if (rule is null)
                {
                    output.WriteLine("The Nirapotta service has not flagged this file with this SHA-256; nothing was changed.");
                    return NotFlagged;
                }
                outcome = Quarantine(store, path, sha, rule, output);
                break;
            case ["--admin-restore", var id]:
                outcome = store.RestoreInPlace(id, CreateNewChecked, DeleteThroughHandle);
                break;
            case ["--admin-delete", var id]:
                outcome = store.Delete(id) ? QuarantineOutcome.Done : QuarantineOutcome.Missing;
                break;
            default:
                output.WriteLine("Usage: --admin-quarantine <path> <sha256> | --admin-restore <id> | --admin-delete <id> | --admin-stop <pid> <start time>");
                return BadArguments;
        }
        output.WriteLine(outcome);
        return outcome == QuarantineOutcome.Done ? 0 : 10 + (int)outcome;
    }

    private static async Task<int> StopAsync(string pidText, string startedText, TextWriter output)
    {
        if (!int.TryParse(pidText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var pid)
            || !long.TryParse(startedText, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var started))
        {
            output.WriteLine("Usage: --admin-stop <pid> <start time>");
            return BadArguments;
        }
        var client = new ServiceClient(IsGenuineService);
        var alerts = await client.TryGetAlertsAsync(CancellationToken.None).ConfigureAwait(false);
        if (alerts is null)
        {
            output.WriteLine("The Nirapotta service did not answer; nothing was changed.");
            return NoService;
        }
        var flagged = Nirapotta.Core.Watch.CommandAuthority.FlaggedProcess(pid, started, alerts, null);
        if (flagged is null)
        {
            // Flagged at a scan without an alert (a medium finding): scan now.
            var scan = await client.TryScanAsync(CancellationToken.None).ConfigureAwait(false);
            if (scan is null)
            {
                output.WriteLine("The Nirapotta service did not answer; nothing was changed.");
                return NoService;
            }
            flagged = Nirapotta.Core.Watch.CommandAuthority.FlaggedProcess(pid, started, [], scan.Assessment.Findings);
        }
        if (flagged is null)
        {
            output.WriteLine("The Nirapotta service has not flagged this process; nothing was changed.");
            return NotFlagged;
        }
        try
        {
            Process.EnterDebugMode();
        }
        catch (InvalidOperationException)
        {
            // without it, some processes cannot be ended; the result says so
        }
        var result = NativeProcess.StopOne(flagged.Pid, flagged.Started, flagged.Image);
        output.WriteLine(result);
        return result switch
        {
            NativeProcess.StopOneResult.Stopped => 0,
            NativeProcess.StopOneResult.Gone => Gone,
            _ => Refused,
        };
    }

    private static QuarantineOutcome Quarantine(QuarantineStore store, string path, string sha, string rule, TextWriter output)
    {
        // Nothing is stopped unless the file is still exactly the one that was flagged.
        var check = QuarantineStore.Check(path, sha);
        if (check is not (QuarantineOutcome.Done or QuarantineOutcome.InUse))
        {
            return check;
        }
        try
        {
            Process.EnterDebugMode(); // Administrators may end other users' and elevated processes
        }
        catch (InvalidOperationException)
        {
            // without it, only some processes can be ended; the result says how many were refused
        }
        var stop = NativeProcess.StopAll(path);
        output.WriteLine($"stopped {stop.Stopped}, refused {stop.Refused}");
        var (outcome, item) = store.Put(path, sha, rule, DateTimeOffset.UtcNow, OpenChecked, DeleteThroughHandle);
        for (var attempt = 0; outcome == QuarantineOutcome.InUse && attempt < 3; attempt++)
        {
            Thread.Sleep(700); // Windows releases a program's file a moment after the process ends
            (outcome, item) = store.Put(path, sha, rule, DateTimeOffset.UtcNow, OpenChecked, DeleteThroughHandle);
        }
        if (item is not null)
        {
            output.WriteLine($"id {item.Id}");
        }
        return outcome;
    }

    /// <returns>Reached: the genuine service answered. Rule: what flagged the file, or null.</returns>
    private static async Task<(bool Reached, string? Rule)> FlaggedByAsync(string path, string sha)
    {
        var client = new ServiceClient(IsGenuineService);
        var alerts = await client.TryGetAlertsAsync(CancellationToken.None).ConfigureAwait(false);
        if (alerts is null)
        {
            return (false, null);
        }
        if (AdminAuthority.FlaggedBy(path, sha, alerts, null) is { } rule)
        {
            return (true, rule);
        }
        // Flagged at a scan without an alert (the first scan's findings, medium ones): scan now.
        var scan = await client.TryScanAsync(CancellationToken.None).ConfigureAwait(false);
        return scan is null ? (false, null) : (true, AdminAuthority.FlaggedBy(path, sha, [], scan.Assessment.Findings));
    }

    /// <summary>The pipe's server must be this very program file, running as the service.</summary>
    private static bool IsGenuineService(NamedPipeClientStream pipe) =>
        GetNamedPipeServerProcessId(pipe.SafePipeHandle, out var pid)
        && NativeProcess.ImagePath(pid) is { } server
        && Environment.ProcessPath is { } self
        && string.Equals(Path.GetFullPath(server), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase);

    private const uint GenericRead = 0x80000000;
    private const uint GenericWrite = 0x40000000;
    private const uint DeleteAccess = 0x00010000;
    private const uint OpenExisting = 3;
    private const uint CreateNewFile = 1;
    private const uint FileAttributeNormal = 0x80;
    private const uint OpenReparsePoint = 0x00200000;

    /// <summary>Opens the original for reading and deleting, shared with nobody, and checks it is where the path says.</summary>
    private static FileStream OpenChecked(string path)
    {
        var handle = CreateFile(path, GenericRead | DeleteAccess, 0, IntPtr.Zero, OpenExisting, OpenReparsePoint, IntPtr.Zero);
        ThrowIfInvalid(handle, path);
        try
        {
            EnsureAt(handle, path);
        }
        catch
        {
            handle.Dispose();
            throw;
        }
        return new FileStream(handle, FileAccess.Read);
    }

    /// <summary>Creates the restored file (fails if anything is there) and checks it is where the path says before anything is written.</summary>
    private static FileStream CreateNewChecked(string path)
    {
        var handle = CreateFile(path, GenericWrite | DeleteAccess, 0, IntPtr.Zero, CreateNewFile, FileAttributeNormal | OpenReparsePoint, IntPtr.Zero);
        ThrowIfInvalid(handle, path);
        var stream = new FileStream(handle, FileAccess.Write);
        try
        {
            EnsureAt(handle, path);
        }
        catch
        {
            DeleteThroughHandle(stream); // the empty file it created somewhere else goes again
            stream.Dispose();
            throw;
        }
        return stream;
    }

    /// <summary>Marks the open file for deletion; Windows removes it when this (only) handle closes.</summary>
    private static void DeleteThroughHandle(FileStream stream)
    {
        byte delete = 1; // FILE_DISPOSITION_INFO.DeleteFile
        if (!SetFileInformationByHandle(stream.SafeFileHandle, 4 /* FileDispositionInfo */, ref delete, 1))
        {
            var error = Marshal.GetLastPInvokeError();
            throw error == 5 ? new UnauthorizedAccessException($"Windows refused to delete {stream.Name}.") : new IOException($"Could not delete {stream.Name} (error {error}).");
        }
    }

    private static void EnsureAt(SafeFileHandle handle, string path)
    {
        var buffer = new char[32768];
        var length = GetFinalPathNameByHandle(handle, buffer, (uint)buffer.Length, 0);
        if (length == 0 || length >= buffer.Length)
        {
            throw new QuarantinePathException("Windows did not say where the file is.");
        }
        var actual = new string(buffer, 0, (int)length);
        if (actual.StartsWith(@"\\?\", StringComparison.Ordinal) && !actual.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            actual = actual[4..];
        }
        if (!string.Equals(actual, Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            throw new QuarantinePathException($"The file is at {actual}, not {path}.");
        }
    }

    private static void ThrowIfInvalid(SafeFileHandle handle, string path)
    {
        if (!handle.IsInvalid)
        {
            return;
        }
        var error = Marshal.GetLastPInvokeError();
        handle.Dispose();
        throw error switch
        {
            2 => new FileNotFoundException(null, path),
            3 => new DirectoryNotFoundException(path),
            5 => new UnauthorizedAccessException(path),
            _ => new IOException($"{path}: error {error}", error), // 32: in use; 80 and 183: already there
        };
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetFileInformationByHandle(SafeFileHandle file, int infoClass, ref byte info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);
}
