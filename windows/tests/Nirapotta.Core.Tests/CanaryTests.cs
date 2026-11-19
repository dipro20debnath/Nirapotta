using System.Text;
using Nirapotta.Core.Canary;

namespace Nirapotta.Core.Tests;

public sealed class CanaryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("nirapotta-canary-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Folder(string name) => Directory.CreateDirectory(Path.Combine(_root, name)).FullName;

    [Fact]
    public void PlacesTwoDecoysPerFolderWithExactContent()
    {
        var placed = CanaryFiles.Place([Folder("Documents"), Folder("Pictures"), Folder("Desktop")]);

        Assert.Equal(6, placed.Count);
        Assert.All(placed, p => Assert.Equal(CanaryState.Intact, Canary.Canary.Inspect(p, File.ReadAllBytes(p), exists: true)));
    }

    [Fact]
    public void MissingFoldersAreSkippedAndTheSameFolderOnlyOnce()
    {
        var docs = Folder("Documents");
        var placed = CanaryFiles.Place([docs, docs, Path.Combine(_root, "nope"), ""]);
        Assert.Equal(2, placed.Count);
    }

    [Fact]
    public void PlacingAgainRepairsAChangedDecoy()
    {
        var docs = Folder("Documents");
        var path = CanaryFiles.Place([docs])[0];
        // In place, as ransomware does (re-creating a hidden file is refused on Windows).
        using (var f = new FileStream(path, FileMode.Open, FileAccess.Write))
        {
            f.SetLength(0);
            f.Write([1, 2, 3]);
        }

        CanaryFiles.Place([docs]);

        Assert.Equal(CanaryState.Intact, Canary.Canary.Inspect(path, File.ReadAllBytes(path), exists: true));
    }

    [Fact]
    public void AnEncryptedOrDeletedDecoyIsNoticed()
    {
        var path = CanaryFiles.Place([Folder("Documents")])[0];
        var encrypted = File.ReadAllBytes(path).Select(b => (byte)(b ^ 0x5A)).ToArray();

        Assert.Equal(CanaryState.Changed, Canary.Canary.Inspect(path, encrypted, exists: true));
        Assert.Equal(CanaryState.Changed, Canary.Canary.Inspect(path, [], exists: true));
        Assert.Equal(CanaryState.Missing, Canary.Canary.Inspect(path, [], exists: false));
    }

    [Fact]
    public void RemoveDeletesOnlyDecoys()
    {
        var docs = Folder("Documents");
        var own = Path.Combine(docs, "thesis.docx");
        File.WriteAllText(own, "mine");
        var placed = CanaryFiles.Place([docs]);

        CanaryFiles.Remove([.. placed, own]);

        Assert.Empty(CanaryFiles.Existing([docs]));
        Assert.True(File.Exists(own));
    }

    [Fact]
    public void TheTextExplainsItselfInBothLanguages()
    {
        var text = Encoding.UTF8.GetString(Canary.Canary.Content(Canary.Canary.TextName));
        Assert.Contains("decoy", text, StringComparison.Ordinal);
        Assert.Contains("ফাঁদ", text, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePdfIsWellFormed()
    {
        var pdf = Encoding.ASCII.GetString(Canary.Canary.Content(Canary.Canary.PdfName));
        Assert.StartsWith("%PDF-1.4\n", pdf, StringComparison.Ordinal);
        Assert.EndsWith("%%EOF\n", pdf, StringComparison.Ordinal);
        // Every xref offset points at its "n 0 obj".
        var xref = pdf.IndexOf("xref\n", StringComparison.Ordinal);
        var startxref = int.Parse(pdf.Split("startxref\n")[1].Split('\n')[0], System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(xref, startxref);
        var entries = pdf[xref..].Split('\n').Skip(3).Take(5).ToList();
        for (var i = 0; i < entries.Count; i++)
        {
            var offset = int.Parse(entries[i][..10], System.Globalization.CultureInfo.InvariantCulture);
            Assert.StartsWith($"{i + 1} 0 obj", pdf[offset..], StringComparison.Ordinal);
            Assert.Equal(20, entries[i].Length + 1); // each entry is exactly 20 bytes with its newline
        }
        var length = int.Parse(pdf.Split("/Length ")[1].Split(' ')[0], System.Globalization.CultureInfo.InvariantCulture);
        var start = pdf.IndexOf(">>\nstream\n", StringComparison.Ordinal) + ">>\nstream\n".Length;
        var stream = pdf[start..pdf.IndexOf("\nendstream", start, StringComparison.Ordinal)];
        Assert.Equal(length, stream.Length);
    }

    [Theory]
    [InlineData(@"C:\Users\rahim\Documents\!Nirapotta-decoy-do-not-edit.txt", true)]
    [InlineData(@"C:\Users\rahim\OneDrive\Pictures\!Nirapotta-decoy-do-not-edit.PDF", true)]
    [InlineData(@"C:\Users\rahim\Documents\thesis.docx", false)]
    [InlineData(@"\\server\share\!Nirapotta-decoy-do-not-edit.txt", false)]
    [InlineData(@"C:\Users\rahim\..\karim\!Nirapotta-decoy-do-not-edit.txt", false)]
    [InlineData(@"Documents\!Nirapotta-decoy-do-not-edit.txt", false)]
    [InlineData("", false)]
    public void OnlyFullLocalDecoyPathsAreAccepted(string path, bool ok) => Assert.Equal(ok, Canary.Canary.IsAcceptablePath(path));
}
