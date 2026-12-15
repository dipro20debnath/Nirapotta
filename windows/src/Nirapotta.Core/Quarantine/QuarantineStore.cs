using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Nirapotta.Core.Autoruns;

namespace Nirapotta.Core.Quarantine;

/// <summary>One program file in quarantine.</summary>
/// <param name="Id">Names the two files in the quarantine folder.</param>
/// <param name="OriginalPath">Where it was, and where "restore" puts it back.</param>
/// <param name="Rule">The rule that flagged it (e.g. WIN-008).</param>
public sealed record QuarantineItem(string Id, string OriginalPath, string Sha256, long Size, DateTimeOffset At, string? Rule, string Key);

public enum QuarantineOutcome
{
    Done,

    /// <summary>No file at the path any more (already removed, or moved).</summary>
    Missing,

    /// <summary>The file is not the one that was judged: it changed since. Scan again first.</summary>
    Changed,

    /// <summary>Windows refused: the file belongs to another user or to Administrators.</summary>
    Denied,

    /// <summary>The file is open in another program (often: the program is still running).</summary>
    InUse,

    /// <summary>Restore: something else already sits at the original path; it is never overwritten.</summary>
    Occupied,

    /// <summary>Restore: the quarantined copy no longer matches its SHA-256.</summary>
    Damaged,

    /// <summary>Not a file Nirapotta acts on (inside the Windows folder, not a full path).</summary>
    NotAllowed,
}

/// <summary>
/// Quarantine in the user's own profile (%LOCALAPPDATA%\Nirapotta\Quarantine). The app does
/// this with the user's own rights, never the service's: a program in quarantine is one the
/// user could have deleted themselves, so Nirapotta cannot be used to remove (or, on restore,
/// to write) anything the user may not. Each file is stored scrambled (XOR with its own random
/// key) so it cannot run and antivirus does not keep finding it; it is not encryption and is
/// not meant to be. A file is moved only if its SHA-256 still matches what was judged.
/// </summary>
public sealed class QuarantineStore(string folder)
{
    private static readonly byte[] Magic = "NIRAPOTTA-Q1\n"u8.ToArray();

    public static string DefaultFolder =>
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Nirapotta", "Quarantine");

    public string Folder => folder;

    /// <summary>What the app offers to quarantine: a full path to a program outside the Windows folder, with the SHA-256 it was judged by.</summary>
    public static bool MayQuarantine(string? path, string? sha256) =>
        !string.IsNullOrWhiteSpace(path)
        && System.IO.Path.IsPathFullyQualified(path)
        && sha256 is { Length: 64 } && sha256.All(Uri.IsHexDigit)
        && !Folders.Classify(path).Contains(Folders.Windows);

    /// <summary>
    /// Whether the file at the path is still the one that was judged, read while it may be running
    /// (others may keep it open). "Stop and quarantine" checks this before stopping anything, so a
    /// file that has changed never costs the user a running program.
    /// </summary>
    public static QuarantineOutcome Check(string path, string expectedSha256)
    {
        if (!MayQuarantine(path, expectedSha256))
        {
            return QuarantineOutcome.NotAllowed;
        }
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            return string.Equals(Convert.ToHexStringLower(SHA256.HashData(stream)), expectedSha256, StringComparison.OrdinalIgnoreCase)
                ? QuarantineOutcome.Done
                : QuarantineOutcome.Changed;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return QuarantineOutcome.Missing;
        }
        catch (UnauthorizedAccessException)
        {
            return QuarantineOutcome.Denied;
        }
        catch (IOException)
        {
            return QuarantineOutcome.InUse;
        }
    }

    public (QuarantineOutcome Outcome, QuarantineItem? Item) Put(string path, string expectedSha256, string? rule, DateTimeOffset now)
    {
        if (!MayQuarantine(path, expectedSha256))
        {
            return (QuarantineOutcome.NotAllowed, null);
        }
        Directory.CreateDirectory(folder);
        var id = now.UtcDateTime.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture) + "-" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var key = RandomNumberGenerator.GetBytes(32);
        var data = DataPath(id);
        try
        {
            QuarantineItem item;
            // Nobody else may change or rename the file while it is read, copied and checked.
            using (var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
                using (var target = new FileStream(data, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    target.Write(Magic);
                    var buffer = new byte[1 << 16];
                    long offset = 0;
                    int read;
                    while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        sha.AppendData(buffer, 0, read);
                        Scramble(buffer.AsSpan(0, read), key, offset);
                        target.Write(buffer, 0, read);
                        offset += read;
                    }
                    var actual = Convert.ToHexStringLower(sha.GetHashAndReset());
                    if (!string.Equals(actual, expectedSha256, StringComparison.OrdinalIgnoreCase))
                    {
                        target.Close();
                        File.Delete(data);
                        return (QuarantineOutcome.Changed, null);
                    }
                    target.Flush(flushToDisk: true);
                    item = new QuarantineItem(id, path, actual, offset, now, rule, Convert.ToBase64String(key));
                }
                File.WriteAllText(MetaPath(id), JsonSerializer.Serialize(item, QuarantineJson.Default.QuarantineItem));
            }
            try
            {
                File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Copied but the original stays: undo, so the program is never in two places.
                Forget(id);
                return (ex is UnauthorizedAccessException ? QuarantineOutcome.Denied : QuarantineOutcome.InUse, null);
            }
            return (QuarantineOutcome.Done, item);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            Forget(id);
            return (QuarantineOutcome.Missing, null);
        }
        catch (UnauthorizedAccessException)
        {
            Forget(id);
            return (QuarantineOutcome.Denied, null);
        }
        catch (IOException)
        {
            // Sharing violation: another program (usually the running program itself) has it open.
            Forget(id);
            return (QuarantineOutcome.InUse, null);
        }
    }

    /// <summary>Puts the file back where it was. Never overwrites; never runs it.</summary>
    public QuarantineOutcome Restore(string id)
    {
        if (Find(id) is not { } item)
        {
            return QuarantineOutcome.Missing;
        }
        if (!MayQuarantine(item.OriginalPath, item.Sha256))
        {
            return QuarantineOutcome.NotAllowed;
        }
        var key = Convert.FromBase64String(item.Key);
        var partial = item.OriginalPath + ".nirapotta-restore";
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(item.OriginalPath)!);
            if (File.Exists(item.OriginalPath))
            {
                return QuarantineOutcome.Occupied;
            }
            using (var source = new FileStream(DataPath(id), FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            using (var target = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var magic = new byte[Magic.Length];
                if (source.ReadAtLeast(magic, magic.Length, throwOnEndOfStream: false) != magic.Length || !magic.AsSpan().SequenceEqual(Magic))
                {
                    target.Close();
                    File.Delete(partial);
                    return QuarantineOutcome.Damaged;
                }
                var buffer = new byte[1 << 16];
                long offset = 0;
                int read;
                while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
                {
                    Scramble(buffer.AsSpan(0, read), key, offset);
                    sha.AppendData(buffer, 0, read);
                    target.Write(buffer, 0, read);
                    offset += read;
                }
                if (!string.Equals(Convert.ToHexStringLower(sha.GetHashAndReset()), item.Sha256, StringComparison.OrdinalIgnoreCase))
                {
                    target.Close();
                    File.Delete(partial);
                    return QuarantineOutcome.Damaged;
                }
            }
            // Fails rather than overwrite if something appeared there meanwhile.
            File.Move(partial, item.OriginalPath, overwrite: false);
            Forget(id);
            return QuarantineOutcome.Done;
        }
        catch (UnauthorizedAccessException)
        {
            TryDelete(partial);
            return QuarantineOutcome.Denied;
        }
        catch (IOException)
        {
            TryDelete(partial);
            return File.Exists(item.OriginalPath) ? QuarantineOutcome.Occupied : QuarantineOutcome.InUse;
        }
    }

    /// <summary>Deletes the quarantined copy for good.</summary>
    public bool Delete(string id)
    {
        if (Find(id) is null)
        {
            return false;
        }
        Forget(id);
        return true;
    }

    /// <summary>Newest first. Entries that cannot be read are skipped.</summary>
    public IReadOnlyList<QuarantineItem> List()
    {
        if (!Directory.Exists(folder))
        {
            return [];
        }
        var items = new List<QuarantineItem>();
        foreach (var meta in Directory.EnumerateFiles(folder, "*.json"))
        {
            if (Read(meta) is { } item && File.Exists(DataPath(item.Id)))
            {
                items.Add(item);
            }
        }
        return items.OrderByDescending(i => i.At).ToList();
    }

    /// <summary>The quarantined item for a finding, if that exact file (path and SHA-256) is in quarantine.</summary>
    public QuarantineItem? FindFile(string path, string sha256) =>
        List().FirstOrDefault(i => string.Equals(i.OriginalPath, path, StringComparison.OrdinalIgnoreCase) && string.Equals(i.Sha256, sha256, StringComparison.OrdinalIgnoreCase));

    private QuarantineItem? Find(string id) =>
        IsId(id) ? Read(MetaPath(id)) : null;

    // Ids come from the user (command line); never let one name a path outside the folder.
    private static bool IsId(string id) =>
        id.Length is > 0 and <= 40 && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static QuarantineItem? Read(string metaPath)
    {
        try
        {
            var item = JsonSerializer.Deserialize(File.ReadAllText(metaPath), QuarantineJson.Default.QuarantineItem);
            return item is not null && IsId(item.Id) && System.IO.Path.GetFileNameWithoutExtension(metaPath) == item.Id ? item : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private void Forget(string id)
    {
        TryDelete(DataPath(id));
        TryDelete(MetaPath(id));
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // left behind; harmless (scrambled, or a half-written restore)
        }
    }

    private string DataPath(string id) => System.IO.Path.Combine(folder, id + ".bin");

    private string MetaPath(string id) => System.IO.Path.Combine(folder, id + ".json");

    private static void Scramble(Span<byte> data, byte[] key, long offset)
    {
        for (var i = 0; i < data.Length; i++)
        {
            data[i] ^= key[(int)((offset + i) % key.Length)];
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(QuarantineItem))]
internal sealed partial class QuarantineJson : JsonSerializerContext;
