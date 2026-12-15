using System.Security.Cryptography;
using Nirapotta.Core.Quarantine;
using Xunit;

namespace Nirapotta.Core.Tests;

public sealed class QuarantineStoreTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "nirapotta-q-" + Guid.NewGuid().ToString("N"));
    private readonly QuarantineStore _store;

    public QuarantineStoreTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "Downloads"));
        _store = new QuarantineStore(Path.Combine(_root, "Quarantine"));
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Plant(string name, byte[] bytes)
    {
        var path = Path.Combine(_root, "Downloads", name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static byte[] Program(int size = 200_000)
    {
        var bytes = RandomNumberGenerator.GetBytes(size);
        bytes[0] = (byte)'M';
        bytes[1] = (byte)'Z';
        return bytes;
    }

    [Fact]
    public void AProgramGoesIntoQuarantineAndComesBackTheSame()
    {
        var bytes = Program();
        var path = Plant("invoice.pdf.exe", bytes);

        var (outcome, item) = _store.Put(path, Sha(bytes), "WIN-008", T0);

        Assert.Equal(QuarantineOutcome.Done, outcome);
        Assert.False(File.Exists(path));
        Assert.NotNull(item);
        Assert.Equal(path, item.OriginalPath);
        Assert.Equal(bytes.Length, item.Size);
        Assert.Equal("WIN-008", item.Rule);
        Assert.Equal(item, Assert.Single(_store.List()));
        Assert.Equal(item, _store.FindFile(path, Sha(bytes).ToUpperInvariant()));

        Assert.Equal(QuarantineOutcome.Done, _store.Restore(item.Id));
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Empty(_store.List());
        Assert.Empty(Directory.GetFiles(_store.Folder));
    }

    [Fact]
    public void TheQuarantinedCopyCannotRunAndDoesNotLookLikeTheProgram()
    {
        var bytes = Program();
        var path = Plant("x.exe", bytes);
        var item = _store.Put(path, Sha(bytes), "WIN-008", T0).Item!;
        var stored = File.ReadAllBytes(Path.Combine(_store.Folder, item.Id + ".bin"));
        Assert.Equal("NIRAPOTTA-Q1\n"u8.ToArray(), stored[..13]);
        Assert.NotEqual((byte)'M', stored[13] ^ 0); // no MZ header: Windows will not start it
        Assert.False(stored.AsSpan(13).SequenceEqual(bytes));
        Assert.DoesNotContain(".exe", Directory.GetFiles(_store.Folder).Select(Path.GetExtension));
    }

    [Fact]
    public void AFileThatChangedSinceItWasJudgedIsLeftAlone()
    {
        var judged = Program();
        var path = Plant("x.exe", Program()); // different bytes now at that path
        Assert.Equal(QuarantineOutcome.Changed, _store.Put(path, Sha(judged), "WIN-008", T0).Outcome);
        Assert.True(File.Exists(path));
        Assert.Empty(_store.List());
        Assert.Empty(Directory.GetFiles(_store.Folder));
    }

    [Fact]
    public void AFileThatIsGoneIsReportedAsGone()
    {
        var path = Path.Combine(_root, "Downloads", "gone.exe");
        Assert.Equal(QuarantineOutcome.Missing, _store.Put(path, new string('a', 64), "WIN-008", T0).Outcome);
        Assert.Empty(_store.List());
    }

    [Theory]
    [InlineData(@"C:\Windows\System32\notepad.exe")]
    [InlineData(@"c:\WINDOWS\explorer.exe")]
    [InlineData(@"relative\x.exe")]
    [InlineData("")]
    public void TheWindowsFolderAndPartialPathsAreNeverTouched(string path) =>
        Assert.Equal(QuarantineOutcome.NotAllowed, _store.Put(path, new string('a', 64), "WIN-011", T0).Outcome);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("zzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzzz")]
    public void WithoutTheJudgedHashNothingIsOffered(string? sha) =>
        Assert.False(QuarantineStore.MayQuarantine(Path.Combine(_root, "Downloads", "x.exe"), sha));

    [Fact]
    public void RestoreNeverOverwritesAFileThatTookItsPlace()
    {
        var bytes = Program();
        var path = Plant("x.exe", bytes);
        var item = _store.Put(path, Sha(bytes), "WIN-008", T0).Item!;
        File.WriteAllText(path, "something new");
        Assert.Equal(QuarantineOutcome.Occupied, _store.Restore(item.Id));
        Assert.Equal("something new", File.ReadAllText(path));
        Assert.Single(_store.List());
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "Downloads"), "*.nirapotta-restore"));
    }

    [Fact]
    public void ADamagedCopyIsNotRestored()
    {
        var bytes = Program();
        var path = Plant("x.exe", bytes);
        var item = _store.Put(path, Sha(bytes), "WIN-008", T0).Item!;
        var data = Path.Combine(_store.Folder, item.Id + ".bin");
        var stored = File.ReadAllBytes(data);
        stored[^1] ^= 0xFF;
        File.WriteAllBytes(data, stored);
        Assert.Equal(QuarantineOutcome.Damaged, _store.Restore(item.Id));
        Assert.False(File.Exists(path));
        Assert.Empty(Directory.GetFiles(Path.Combine(_root, "Downloads")));
    }

    [Fact]
    public void RestoreRecreatesAFolderThatWasRemoved()
    {
        var dir = Path.Combine(_root, "Downloads", "setup-tmp");
        Directory.CreateDirectory(dir);
        var bytes = Program(1000);
        var path = Path.Combine(dir, "x.exe");
        File.WriteAllBytes(path, bytes);
        var item = _store.Put(path, Sha(bytes), "WIN-008", T0).Item!;
        Directory.Delete(dir);
        Assert.Equal(QuarantineOutcome.Done, _store.Restore(item.Id));
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void DeleteRemovesTheCopyForGood()
    {
        var bytes = Program();
        var item = _store.Put(Plant("x.exe", bytes), Sha(bytes), "WIN-011", T0).Item!;
        Assert.True(_store.Delete(item.Id));
        Assert.Empty(_store.List());
        Assert.Empty(Directory.GetFiles(_store.Folder));
        Assert.False(_store.Delete(item.Id));
        Assert.Equal(QuarantineOutcome.Missing, _store.Restore(item.Id));
    }

    [Theory]
    [InlineData("../../x")]
    [InlineData(@"..\x")]
    [InlineData("a/b")]
    [InlineData("")]
    public void AnIdCannotPointOutsideTheQuarantineFolder(string id)
    {
        Assert.Equal(QuarantineOutcome.Missing, _store.Restore(id));
        Assert.False(_store.Delete(id));
    }

    [Fact]
    public void AnEmptyFileAndNewestFirst()
    {
        var empty = Plant("empty.exe", []);
        Assert.Equal(QuarantineOutcome.Done, _store.Put(empty, Sha([]), "WIN-008", T0).Outcome);
        var bytes = Program(10);
        _store.Put(Plant("later.exe", bytes), Sha(bytes), "WIN-008", T0.AddMinutes(1));
        Assert.Equal(["later.exe", "empty.exe"], _store.List().Select(i => Path.GetFileName(i.OriginalPath)));
        Assert.Equal(QuarantineOutcome.Done, _store.Restore(_store.List()[1].Id));
        Assert.Empty(File.ReadAllBytes(empty));
    }

    [Fact]
    public void AMetadataFileForSomethingElseIsIgnored()
    {
        Directory.CreateDirectory(_store.Folder);
        File.WriteAllText(Path.Combine(_store.Folder, "junk.json"), "{ not json");
        File.WriteAllText(Path.Combine(_store.Folder, "other.json"), "{\"id\":\"different\",\"originalPath\":\"/x\",\"sha256\":\"\",\"size\":0,\"at\":\"2026-01-01T00:00:00Z\",\"key\":\"\"}");
        Assert.Empty(_store.List());
    }

    [Fact]
    public void TheCheckBeforeStoppingAnythingNeedsTheSameFile()
    {
        var bytes = Program();
        var path = Plant("x.exe", bytes);
        Assert.Equal(QuarantineOutcome.Done, QuarantineStore.Check(path, Sha(bytes)));
        Assert.Equal(QuarantineOutcome.Changed, QuarantineStore.Check(path, Sha(Program())));
        Assert.Equal(QuarantineOutcome.Missing, QuarantineStore.Check(path + ".gone", Sha(bytes)));
        Assert.Equal(QuarantineOutcome.NotAllowed, QuarantineStore.Check(@"C:\Windows\x.exe", Sha(bytes)));
        // Read while another program has it open (as a running program's file is).
        using (new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
        {
            Assert.Equal(QuarantineOutcome.Done, QuarantineStore.Check(path, Sha(bytes)));
        }
        Assert.True(File.Exists(path));
    }

    // The Administrator helper (decision 040): opens by handle, deletes through it, writes back into a new file.

    private static FileStream OpenLocked(string p) => new(p, FileMode.Open, FileAccess.Read, FileShare.None);

    [Fact]
    public void TheHelperDeletesThroughItsOwnHandle()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);
        var removedWhileOpen = false;

        // Shared for delete only so the test can delete by name on every OS; the helper deletes through the handle itself.
        var (outcome, item) = _store.Put(path, Sha(bytes), "WIN-010", T0, p => new FileStream(p, FileMode.Open, FileAccess.Read, FileShare.Delete), source =>
        {
            Assert.True(source.CanRead); // still open: the delete goes through this handle, not the name
            File.Delete(path);
            removedWhileOpen = true;
        });

        Assert.Equal(QuarantineOutcome.Done, outcome);
        Assert.True(removedWhileOpen);
        Assert.False(File.Exists(path));
        Assert.Equal(item, Assert.Single(_store.List()));
    }

    [Fact]
    public void AFileThatIsNotWhereItsPathSaysIsLeftAlone()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);

        var (outcome, item) = _store.Put(path, Sha(bytes), null, T0, _ => throw new QuarantinePathException("a folder on the way is a link"), _ => Assert.Fail("must not delete"));

        Assert.Equal(QuarantineOutcome.NotAllowed, outcome);
        Assert.Null(item);
        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Empty(_store.List());
    }

    [Fact]
    public void WhenTheHandleDeleteIsRefusedNothingIsKept()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);

        var (outcome, _) = _store.Put(path, Sha(bytes), null, T0, OpenLocked, _ => throw new UnauthorizedAccessException());

        Assert.Equal(QuarantineOutcome.Denied, outcome);
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_store.Folder));
    }

    [Fact]
    public void TheHelperChecksTheHashBeforeDeleting()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);

        var (outcome, _) = _store.Put(path, new string('0', 64), null, T0, OpenLocked, _ => Assert.Fail("must not delete"));

        Assert.Equal(QuarantineOutcome.Changed, outcome);
        Assert.True(File.Exists(path));
        Assert.Empty(Directory.GetFiles(_store.Folder));
    }

    private static FileStream CreateNew(string p) => new(p, FileMode.CreateNew, FileAccess.Write, FileShare.None);

    [Fact]
    public void RestoreInPlaceWritesTheSameFileBack()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);
        var (_, item) = _store.Put(path, Sha(bytes), "WIN-010", T0);

        Assert.Equal(QuarantineOutcome.Done, _store.RestoreInPlace(item!.Id, CreateNew, _ => Assert.Fail("not damaged")));

        Assert.Equal(bytes, File.ReadAllBytes(path));
        Assert.Empty(_store.List());
        Assert.False(File.Exists(path + ".nirapotta-restore"));
    }

    [Fact]
    public void RestoreInPlaceNeverOverwritesNorFollowsAMovedFolder()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);
        var (_, item) = _store.Put(path, Sha(bytes), null, T0);

        Assert.Equal(QuarantineOutcome.NotAllowed, _store.RestoreInPlace(item!.Id, _ => throw new QuarantinePathException("moved"), _ => { }));
        File.WriteAllText(path, "placeholder");
        Assert.Equal(QuarantineOutcome.Occupied, _store.RestoreInPlace(item.Id, CreateNew, _ => { }));
        Assert.Equal("placeholder", File.ReadAllText(path));
        Assert.Single(_store.List());
    }

    [Fact]
    public void RestoreInPlaceDoesNotRecreateAMissingFolder()
    {
        var bytes = Program();
        var folder = Path.Combine(_root, "Downloads", "Vendor");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "tool.exe");
        File.WriteAllBytes(path, bytes);
        var (_, item) = _store.Put(path, Sha(bytes), null, T0);
        Directory.Delete(folder);

        Assert.Equal(QuarantineOutcome.Missing, _store.RestoreInPlace(item!.Id, CreateNew, _ => { }));
        Assert.False(Directory.Exists(folder));
        Assert.Single(_store.List());
    }

    [Fact]
    public void RestoreInPlaceDiscardsADamagedCopyThroughItsHandle()
    {
        var bytes = Program();
        var path = Plant("tool.exe", bytes);
        var (_, item) = _store.Put(path, Sha(bytes), null, T0);
        var data = Path.Combine(_store.Folder, item!.Id + ".bin");
        var stored = File.ReadAllBytes(data);
        stored[^1] ^= 0xFF;
        File.WriteAllBytes(data, stored);
        var discarded = false;

        var outcome = _store.RestoreInPlace(item.Id, CreateNew, target =>
        {
            target.Close();
            File.Delete(path);
            discarded = true;
        });

        Assert.Equal(QuarantineOutcome.Damaged, outcome);
        Assert.True(discarded);
        Assert.False(File.Exists(path));
        Assert.Single(_store.List());
    }

    [Fact]
    public void TheListEntryHasNoKey()
    {
        var bytes = Program();
        var (_, item) = _store.Put(Plant("tool.exe", bytes), Sha(bytes), "WIN-010", T0);
        var entry = item!.Entry();
        Assert.Equal((item.Id, item.OriginalPath, item.Sha256, item.Size, item.At, item.Rule), (entry.Id, entry.OriginalPath, entry.Sha256, entry.Size, entry.At, entry.Rule));
        Assert.DoesNotContain(typeof(QuarantineEntry).GetProperties(), p => p.Name == "Key");
    }
}
