using System.Globalization;
using System.Text;

namespace Nirapotta.Core.Canary;

/// <summary>What the service finds when it looks at a decoy.</summary>
public enum CanaryState
{
    Intact,
    Changed,
    Missing,
}

/// <summary>
/// Ransomware early warning: small decoy files in the user's Documents, Pictures and Desktop.
/// Ransomware changes every file it reaches; when one of these changes or is renamed, the
/// service raises a critical alert. The user turns it on in the app (it writes the files as
/// the user); the service only watches. The content is fixed, so the service can tell an
/// intact decoy from an encrypted one byte for byte.
/// </summary>
public static class Canary
{
    // "!" sorts before letters, so tools that walk a folder in name order reach these first.
    public const string TextName = "!Nirapotta-decoy-do-not-edit.txt";
    public const string PdfName = "!Nirapotta-decoy-do-not-edit.pdf";

    public static IReadOnlyList<string> FileNames { get; } = [TextName, PdfName];

    /// <summary>The service watches at most this many decoys (all users together).</summary>
    public const int MaxWatched = 24;

    private const string Explanation =
        "Nirapotta ransomware early warning\r\n" +
        "This file is a decoy. Nirapotta watches it: if a program changes or renames it, that is what ransomware does, and you get an alert at once.\r\n" +
        "Please do not open, edit, move or delete it. To remove the decoys, turn off \"Ransomware early warning\" in Nirapotta.\r\n" +
        "\r\n" +
        "নিরাপত্তার র‍্যানসমওয়্যার আগাম সতর্কতা\r\n" +
        "এই ফাইলটি একটি ফাঁদ। নিরাপত্তা এটি পাহারা দেয়: কোনো প্রোগ্রাম এটি বদলালে বা নাম পাল্টালে বুঝতে হবে র‍্যানসমওয়্যার কাজ করছে, আর সাথে সাথে সতর্কতা আসে।\r\n" +
        "দয়া করে এটি খুলবেন, বদলাবেন, সরাবেন বা মুছবেন না। ফাঁদগুলো সরাতে নিরাপত্তায় \"র‍্যানসমওয়্যার আগাম সতর্কতা\" বন্ধ করুন।\r\n";

    private static readonly byte[] TextBytes = [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(Explanation)];
    private static readonly byte[] PdfBytes = BuildPdf();

    public static ReadOnlySpan<byte> Content(string fileName) =>
        string.Equals(fileName, PdfName, StringComparison.OrdinalIgnoreCase) ? PdfBytes : TextBytes;

    public static bool IsCanaryName(string fileName) => FileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase);

    /// <param name="bytes">The file's content, or null when it does not exist.</param>
    public static CanaryState Inspect(string path, ReadOnlySpan<byte> bytes, bool exists) =>
        !exists ? CanaryState.Missing
        : bytes.SequenceEqual(Content(FileName(path))) ? CanaryState.Intact
        : CanaryState.Changed;

    /// <summary>
    /// What the service accepts to watch, from any local user over the pipe: a full local path
    /// (no network share, no "..") ending in one of the decoy names. The service also checks that
    /// the file exists with exactly the decoy content before watching it.
    /// </summary>
    public static bool IsAcceptablePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 260 || path.StartsWith(@"\\", StringComparison.Ordinal)
            || path.Contains("..", StringComparison.Ordinal) || path.IndexOfAny(Path.GetInvalidPathChars()) >= 0)
        {
            return false;
        }
        // Windows paths (C:\...) and, for the tests on other systems, rooted paths.
        var rooted = (path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\') || (!OperatingSystem.IsWindows() && Path.IsPathRooted(path));
        return rooted && IsCanaryName(FileName(path));
    }

    /// <summary>The last part of a Windows or Unix path (Path.GetFileName on Linux keeps backslashes).</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['\\', '/']) + 1)..];

    /// <summary>A one-page PDF that opens in any reader and says what the file is.</summary>
    private static byte[] BuildPdf()
    {
        const string text = "BT /F1 14 Tf 50 780 Td (Nirapotta ransomware early warning: this file is a decoy.) Tj " +
                            "0 -22 Td (Please do not edit, move or delete it. Turn the early warning off in Nirapotta to remove it.) Tj ET";
        string[] objects =
        [
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 >>",
            "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 595 842] /Resources << /Font << /F1 4 0 R >> >> /Contents 5 0 R >>",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
            string.Create(CultureInfo.InvariantCulture, $"<< /Length {text.Length} >>\nstream\n{text}\nendstream"),
        ];
        var pdf = new StringBuilder("%PDF-1.4\n");
        var offsets = new List<int>();
        for (var i = 0; i < objects.Length; i++)
        {
            offsets.Add(pdf.Length);
            pdf.Append(CultureInfo.InvariantCulture, $"{i + 1} 0 obj\n{objects[i]}\nendobj\n");
        }
        var xref = pdf.Length;
        pdf.Append(CultureInfo.InvariantCulture, $"xref\n0 {objects.Length + 1}\n0000000000 65535 f \n");
        foreach (var o in offsets)
        {
            pdf.Append(CultureInfo.InvariantCulture, $"{o:D10} 00000 n \n");
        }
        pdf.Append(CultureInfo.InvariantCulture, $"trailer\n<< /Size {objects.Length + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return Encoding.ASCII.GetBytes(pdf.ToString());
    }
}

/// <summary>Placing and removing the decoys, run by the app as the signed-in user.</summary>
public static class CanaryFiles
{
    // FILE_ATTRIBUTE_PINNED: OneDrive keeps the file on this computer ("Always keep on this device"),
    // so the service can still read it after Files On-Demand would have moved it to the cloud.
    private const FileAttributes Pinned = (FileAttributes)0x80000;

    /// <summary>The decoy paths for these folders (Documents, Pictures, Desktop), whether or not they exist.</summary>
    public static IReadOnlyList<string> PathsIn(IEnumerable<string> folders) =>
        folders.Where(f => !string.IsNullOrEmpty(f)).Distinct(StringComparer.OrdinalIgnoreCase)
            .SelectMany(f => Canary.FileNames.Select(n => Path.Combine(f, n))).ToList();

    /// <summary>Writes every decoy that is missing or not exactly right; returns the ones in place.</summary>
    public static IReadOnlyList<string> Place(IEnumerable<string> folders, string? oneDriveRoot = null)
    {
        var placed = new List<string>();
        foreach (var path in PathsIn(folders.Where(Directory.Exists)))
        {
            if (File.Exists(path))
            {
                File.SetAttributes(path, FileAttributes.Normal); // a hidden file cannot be overwritten
            }
            File.WriteAllBytes(path, Canary.Content(Canary.FileName(path)));
            if (OperatingSystem.IsWindows())
            {
                var attributes = FileAttributes.Hidden;
                if (oneDriveRoot is { Length: > 0 } && path.StartsWith(oneDriveRoot, StringComparison.OrdinalIgnoreCase))
                {
                    attributes |= Pinned;
                }
                File.SetAttributes(path, attributes);
            }
            placed.Add(path);
        }
        return placed;
    }

    public static IReadOnlyList<string> Existing(IEnumerable<string> folders) => PathsIn(folders).Where(File.Exists).ToList();

    public static void Remove(IEnumerable<string> paths)
    {
        foreach (var path in paths.Where(p => Canary.IsCanaryName(Canary.FileName(p)) && File.Exists(p)))
        {
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
        }
    }
}
