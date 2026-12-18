using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Nirapotta.Core.Autoruns;
using Nirapotta.Core.Checks;

namespace Nirapotta.Core.Rules;

public sealed record LocalizedText(string Bn = "", string En = "");

public sealed record RuleMatch(
    IReadOnlyList<string>? Location = null,
    IReadOnlyList<string>? ImageIn = null,
    IReadOnlyList<string>? Exe = null,
    IReadOnlyList<string>? ArgsMatch = null,
    bool? Missing = null,
    bool? UnquotedSpace = null,
    IReadOnlyList<string>? Signature = null,
    bool? KnownBad = null,
    string? Check = null,
    string? Status = null);

public sealed record RuleSpec(string Id, string Severity, RuleMatch Match, LocalizedText? Title = null, LocalizedText? Why = null, LocalizedText? Fix = null)
{
    [JsonIgnore]
    public int Rank => Severity switch { "critical" => 3, "high" => 2, "medium" => 1, _ => 0 };
}

public sealed record Scoring(int Critical, int High, int Medium, int Low, int PerRuleMaxCount, int CapWhenCritical, int CapWhenHigh)
{
    public int Weight(string severity) => severity switch { "critical" => Critical, "high" => High, "medium" => Medium, _ => Low };
}

public sealed record RuleSet(int SchemaVersion, string Platform, Scoring Scoring, IReadOnlyList<RuleSpec> Rules)
{
    /// <summary>data/rules/windows.json, embedded in this assembly at build time.</summary>
    public static RuleSet LoadEmbedded()
    {
        using var stream = typeof(RuleSet).Assembly.GetManifestResourceStream("Nirapotta.Rules.windows.json")
            ?? throw new InvalidOperationException("Embedded windows.json rules are missing.");
        return Parse(stream);
    }

    public static RuleSet Parse(Stream json) =>
        JsonSerializer.Deserialize(json, RulesJson.Default.RuleSet) ?? throw new InvalidDataException("Empty rule file.");
}

/// <param name="Subject">What the finding is about: a startup entry's name, or null for a check.</param>
/// <param name="Detail">The command line for startup entries.</param>
/// <param name="Path">The program file, when it is on disk: what "stop and quarantine" acts on.</param>
/// <param name="Sha256">That file's SHA-256 when it was judged; quarantine refuses a file that has changed since.</param>
/// <param name="Process">A running command (decision 042): what "stop this command" acts on. Never the program file:
/// powershell.exe is Windows' own and is not quarantined.</param>
public sealed record Finding(string RuleId, string Severity, string? CheckId, string? Subject, string? Detail, LocalizedText? Title, LocalizedText? Why, LocalizedText? Fix, string? Path = null, string? Sha256 = null, ProcessRef? Process = null);

/// <summary>One running process, exactly: its id, its start time (FILETIME, UTC) and its program.</summary>
public sealed record ProcessRef(int Pid, long Started, string Image);

/// <param name="FeedChecked">Whether programs were compared with the threat list of known malware.</param>
/// <param name="StaleFeedMade">When that list is past its expiry date (it could not be updated): the day it was made.</param>
public sealed record Assessment(int Score, IReadOnlyList<Finding> Findings, int AutorunCount, int ProcessCount = 0, bool FeedChecked = false, DateTimeOffset? StaleFeedMade = null)
{
    /// <summary>Notes whether the scan had the threat list, and its date when it was out of date, so the app can say so.</summary>
    public Assessment WithFeed(Feed.ThreatFeed? feed, DateTimeOffset now) =>
        this with { FeedChecked = feed is not null, StaleFeedMade = feed is not null && feed.IsExpired(now) ? feed.Generated : null };
}

/// <summary>
/// Same formula as the Android engine (docs/DECISIONS.md 012): one finding per subject,
/// its most severe rule; score = 100 − Σ weight × min(count, perRuleMaxCount);
/// critical caps the score at capWhenCritical, high at capWhenHigh.
/// </summary>
public sealed class RiskEngine(RuleSet rules)
{
    /// <summary>The pipe carries at most this many findings, most severe first (threat model D1: PipeProtocol.MaxMessageBytes); the score counts all of them.</summary>
    public const int MaxFindings = 25;

    /// <summary>Service command lines can be very long; the finding shows only the start.</summary>
    public const int MaxDetailChars = 300;

    /// <summary>
    /// A finding carries its program's path for "stop and quarantine" only up to this length, so
    /// 25 findings still fit the pipe; a longer path (Windows allows 32,767) gets no button.
    /// </summary>
    public const int MaxPathChars = 1024;

    private readonly Dictionary<string, Regex> _regex = [];

    public Assessment Assess(IReadOnlyList<CheckResult> checks, IReadOnlyList<AutorunEntry> autoruns)
    {
        var findings = new List<Finding>();
        foreach (var c in checks)
        {
            var rule = rules.Rules
                .Where(r => r.Match.Check == c.Id && r.Match.Status == c.Status.ToString())
                .MaxBy(r => r.Rank);
            if (rule is not null)
            {
                findings.Add(new Finding(rule.Id, rule.Severity, c.Id, null, null, null, null, null));
            }
        }
        foreach (var e in autoruns)
        {
            var rule = rules.Rules.Where(r => r.Match.Check is null && Matches(r.Match, e)).MaxBy(r => r.Rank);
            if (rule is not null)
            {
                var command = e.Command.Length > MaxDetailChars ? e.Command[..MaxDetailChars] + "…" : e.Command;
                var detail = e.Sha256 is { Length: > 0 } sha ? $"{command} · SHA-256 {sha}" : command;
                var onDisk = e.ImageExists && e.Sha256 is { Length: > 0 } && e.ImagePath is { Length: <= MaxPathChars };
                var process = e is { ProcessId: { } pid, ProcessStarted: { } started, ImagePath: { Length: > 0 and <= MaxPathChars } image } ? new ProcessRef(pid, started, image) : null;
                findings.Add(new Finding(rule.Id, rule.Severity, null, $"{e.Location}: {e.Name}", detail, rule.Title, rule.Why, rule.Fix, onDisk ? e.ImagePath : null, onDisk ? e.Sha256 : null, process));
            }
        }
        var ordered = findings.OrderByDescending(f => Rank(f.Severity)).ThenBy(f => f.RuleId, StringComparer.Ordinal).ToList();
        var processes = autoruns.Count(e => e.Location == AutorunLocation.Process);
        return new Assessment(Score(ordered), ordered.Take(MaxFindings).ToList(), autoruns.Count - processes, processes);
    }

    public int Score(IReadOnlyList<Finding> findings)
    {
        var s = rules.Scoring;
        var score = 100 - findings.GroupBy(f => f.RuleId).Sum(g => s.Weight(g.First().Severity) * Math.Min(g.Count(), s.PerRuleMaxCount));
        if (findings.Any(f => f.Severity == "critical"))
        {
            score = Math.Min(score, s.CapWhenCritical);
        }
        else if (findings.Any(f => f.Severity == "high"))
        {
            score = Math.Min(score, s.CapWhenHigh);
        }
        return Math.Clamp(score, 0, 100);
    }

    private static int Rank(string severity) => severity switch { "critical" => 3, "high" => 2, "medium" => 1, _ => 0 };

    private bool Matches(RuleMatch m, AutorunEntry e)
    {
        if (m.Location is { Count: > 0 } && !m.Location.Contains(e.Location.ToString()))
        {
            return false;
        }
        if (m.ImageIn is { Count: > 0 })
        {
            var folders = Folders.Classify(e.ImagePath);
            if (!m.ImageIn.Any(folders.Contains))
            {
                return false;
            }
        }
        if (m.Exe is { Count: > 0 })
        {
            var exe = Path.GetFileName(e.ImagePath?.Replace('\\', '/') ?? "").ToLowerInvariant();
            if (!m.Exe.Contains(exe))
            {
                return false;
            }
        }
        if (m.ArgsMatch is { Count: > 0 } && !m.ArgsMatch.Any(rx => Pattern(rx).IsMatch(e.Arguments)))
        {
            return false;
        }
        if (m.Missing is { } missing && e.ImageExists == missing)
        {
            return false;
        }
        if (m.UnquotedSpace is { } unquoted && e.UnquotedSpace != unquoted)
        {
            return false;
        }
        if (m.Signature is { Count: > 0 } && !m.Signature.Contains(e.Signature.ToString()))
        {
            return false;
        }
        if (m.KnownBad is { } bad && e.KnownBad != bad)
        {
            return false;
        }
        return true;
    }

    private Regex Pattern(string rx)
    {
        lock (_regex)
        {
            if (!_regex.TryGetValue(rx, out var r))
            {
                r = new Regex(rx, RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
                _regex[rx] = r;
            }
            return r;
        }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(RuleSet))]
internal sealed partial class RulesJson : JsonSerializerContext;
