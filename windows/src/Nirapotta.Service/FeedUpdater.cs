using System.Globalization;
using Nirapotta.Core.Feed;
using Nirapotta.Core.Storage;

namespace Nirapotta.Service;

/// <summary>
/// Keeps the signed threat feed up to date: downloads feed.json and feed.json.sig from the
/// project's GitHub release every 12 hours, checks them with <see cref="FeedVerifier"/> and
/// saves accepted copies in the data folder. Does nothing while no public key is pinned.
/// </summary>
internal sealed partial class FeedUpdater(EventStore store, string dataDir, ILogger<FeedUpdater> logger) : IDisposable
{
    public const string FeedUrl = "https://github.com/dipro20debnath/Nirapotta/releases/download/feed/feed.json";
    private const string VersionKey = "feed.version";
    private static readonly TimeSpan Interval = TimeSpan.FromHours(12);

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(60), MaxResponseContentBufferSize = FeedVerifier.MaxBytes };
    private volatile ThreatFeed? _feed;

    public ThreatFeed? Current => _feed;

    public bool IsKnownBad(string? sha256) => sha256 is not null && _feed?.Sha256.Contains(sha256) == true;

    /// <summary>"off", or the version and whether it is out of date, for the scan log.</summary>
    public string Describe(DateTimeOffset now) => _feed switch
    {
        null => FeedVerifier.PinnedKey.Length == 0 ? "off" : "none",
        var f => string.Create(CultureInfo.InvariantCulture, $"{f.Version}{(f.IsExpired(now) ? "(stale)" : "")}/{f.Sha256.Count}"),
    };

    private string JsonPath => Path.Combine(dataDir, "feed.json");

    private string SigPath => Path.Combine(dataDir, "feed.json.sig");

    public async Task RunAsync(CancellationToken ct)
    {
        if (FeedVerifier.PinnedKey.Length == 0)
        {
            LogOff(logger);
            return;
        }
        await LoadSavedAsync(ct).ConfigureAwait(false);
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await UpdateAsync(ct).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                LogDownloadFailed(logger, ex.Message);
            }
        }
        while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false));
    }

    private async Task LoadSavedAsync(CancellationToken ct)
    {
        if (!File.Exists(JsonPath) || !File.Exists(SigPath))
        {
            return;
        }
        var check = FeedVerifier.Verify(
            await File.ReadAllBytesAsync(JsonPath, ct).ConfigureAwait(false),
            await File.ReadAllTextAsync(SigPath, ct).ConfigureAwait(false),
            FeedVerifier.PinnedKey, await LastVersionAsync(ct).ConfigureAwait(false), DateTimeOffset.UtcNow, allowExpired: true);
        if (check.Accepted)
        {
            _feed = check.Feed;
        }
        else
        {
            LogRejected(logger, "saved copy", check.Rejection.ToString());
        }
    }

    private async Task UpdateAsync(CancellationToken ct)
    {
        byte[] json;
        string sig;
        try
        {
            json = await _http.GetByteArrayAsync(new Uri(FeedUrl), ct).ConfigureAwait(false);
            sig = await _http.GetStringAsync(new Uri(FeedUrl + ".sig"), ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Offline is normal; try again next time.
            LogDownloadFailed(logger, ex.Message);
            return;
        }
        var check = FeedVerifier.Verify(json, sig, FeedVerifier.PinnedKey, await LastVersionAsync(ct).ConfigureAwait(false), DateTimeOffset.UtcNow);
        if (!check.Accepted)
        {
            LogRejected(logger, FeedUrl, check.Rejection.ToString());
            if (check.Rejection is FeedRejection.BadSignature or FeedRejection.Rollback)
            {
                await store.AppendAsync("feed.rejected", Severity.Medium, $"Threat feed refused: {check.Rejection}", ct: ct).ConfigureAwait(false);
            }
            return;
        }
        if (check.Feed!.Version == _feed?.Version)
        {
            return;
        }
        await File.WriteAllBytesAsync(JsonPath + ".tmp", json, ct).ConfigureAwait(false);
        await File.WriteAllTextAsync(SigPath + ".tmp", sig, ct).ConfigureAwait(false);
        File.Move(JsonPath + ".tmp", JsonPath, overwrite: true);
        File.Move(SigPath + ".tmp", SigPath, overwrite: true);
        await store.SetValueAsync(VersionKey, check.Feed.Version.ToString(CultureInfo.InvariantCulture), ct).ConfigureAwait(false);
        _feed = check.Feed;
        await store.AppendAsync("feed.updated", Severity.Info,
            string.Create(CultureInfo.InvariantCulture, $"Threat feed {check.Feed.Version}: {check.Feed.Sha256.Count} hashes, {check.Feed.Domains.Count} domains"), ct: ct).ConfigureAwait(false);
    }

    private async Task<long> LastVersionAsync(CancellationToken ct) =>
        long.TryParse(await store.GetValueAsync(VersionKey, ct).ConfigureAwait(false), NumberStyles.None, CultureInfo.InvariantCulture, out var v) ? v : 0;

    public void Dispose() => _http.Dispose();

    [LoggerMessage(Level = LogLevel.Information, Message = "Threat feed is off: no public key is pinned in this build")]
    private static partial void LogOff(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Threat feed from {Source} refused: {Reason}")]
    private static partial void LogRejected(ILogger logger, string source, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Threat feed download failed: {Error}")]
    private static partial void LogDownloadFailed(ILogger logger, string error);
}
