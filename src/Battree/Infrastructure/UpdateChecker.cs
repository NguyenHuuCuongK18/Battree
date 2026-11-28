using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Battree.Core;

namespace Battree.Infrastructure;

internal sealed class UpdateChecker
{
    private sealed class State
    {
        public DateTimeOffset NextCheckUtc { get; set; }
        public string? ETag { get; set; }
        public string? CachedRelease { get; set; }
        public string? NotifiedVersion { get; set; }
    }
    private readonly string _path = Path.Combine(AppLog.DataDirectory, "updates.json");
    private readonly State _state;
    private readonly Version _installed = Version.Parse(Program.DisplayVersion);
    public ReleaseUpdate? Available { get; private set; }
    public bool IsDue => DateTimeOffset.UtcNow >= _state.NextCheckUtc;
    public UpdateChecker()
    {
        try { _state = JsonSerializer.Deserialize<State>(File.ReadAllText(_path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { _state = new(); }
        if (_state.NextCheckUtc > DateTimeOffset.UtcNow.AddDays(1)) _state.NextCheckUtc = default;
        try { SetAvailable(_state.CachedRelease); }
        catch (JsonException) { _state.CachedRelease = null; _state.ETag = null; }
    }
    public async Task<string> CheckAsync(CancellationToken ct)
    {
        _state.NextCheckUtc = DateTimeOffset.UtcNow.AddHours(6);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 1024 * 1024 };
            client.DefaultRequestHeaders.UserAgent.ParseAdd($"Battree/{Program.DisplayVersion}");
            client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            if (EntityTagHeaderValue.TryParse(_state.ETag, out var etag)) client.DefaultRequestHeaders.IfNoneMatch.Add(etag);
            using var response = await client.GetAsync(ReleaseUpdate.LatestApi, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                _state.ETag = null; _state.CachedRelease = null; Available = null;
                return "No public release is published yet.";
            }
            if (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter?.Date ?? DateTimeOffset.UtcNow.Add(response.Headers.RetryAfter?.Delta ?? TimeSpan.FromHours(6));
                if (response.Headers.TryGetValues("X-RateLimit-Reset", out var values) && long.TryParse(values.FirstOrDefault(), out var unix) && unix is > 0 and < 253402300799)
                    retry = DateTimeOffset.FromUnixTimeSeconds(unix) > retry ? DateTimeOffset.FromUnixTimeSeconds(unix) : retry;
                if (retry > _state.NextCheckUtc) _state.NextCheckUtc = retry;
                return "GitHub temporarily limited update checks. Battree will try later.";
            }
            if (response.StatusCode != HttpStatusCode.NotModified)
            {
                response.EnsureSuccessStatusCode();
                var json = await response.Content.ReadAsStringAsync(ct);
                var release = ReleaseUpdate.Parse(json);
                if (release is null) return "The latest release has no supported stable version tag.";
                _state.CachedRelease = JsonSerializer.Serialize(new { tag_name = release.Version.ToString(), html_url = release.Page.AbsoluteUri, draft = false, prerelease = false });
                _state.ETag = response.Headers.ETag?.ToString();
            }
            SetAvailable(_state.CachedRelease);
            return Available is { } update ? $"Battree {update.Version} is available." : "Battree is up to date.";
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return "Update check timed out. Battree will try later."; }
        catch (Exception ex) when (ex is HttpRequestException or JsonException)
        { AppLog.Write("Update check unavailable", ex); return "Could not check GitHub. Battree will try later."; }
        finally { Save(); }
    }
    public bool TakeNotification()
    {
        if (Available is not { } update || _state.NotifiedVersion == update.Version.ToString()) return false;
        _state.NotifiedVersion = update.Version.ToString(); Save(); return true;
    }
    private void SetAvailable(string? json)
    {
        var release = json is null ? null : ReleaseUpdate.Parse(json);
        Available = release?.IsNewerThan(_installed) == true ? release : null;
    }
    private void Save()
    {
        try
        {
            Directory.CreateDirectory(AppLog.DataDirectory);
            File.WriteAllText(_path + ".tmp", JsonSerializer.Serialize(_state));
            File.Move(_path + ".tmp", _path, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { AppLog.Write("Cannot save update check state", ex); }
    }
}
