using System.Text.Json;

namespace Battree.Core;

public sealed record ReleaseUpdate(Version Version, Uri Page)
{
    public const string Repository = "NguyenHuuCuongK18/Battree";
    public static readonly Uri LatestApi = new($"https://api.github.com/repos/{Repository}/releases/latest");
    public static readonly Uri ReleasesPage = new($"https://github.com/{Repository}/releases");

    public static ReleaseUpdate? Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("prerelease", out var pre) || pre.ValueKind != JsonValueKind.False ||
            !root.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String ||
            !root.TryGetProperty("html_url", out var page) || page.ValueKind != JsonValueKind.String) return null;
        var name = tag.GetString()!;
        if (name.StartsWith('v')) name = name[1..];
        // Ignore prerelease/metadata/non-version tags instead of guessing release order.
        if (name.Length > 32 || !name.All(c => char.IsAsciiDigit(c) || c == '.') || !Version.TryParse(name, out var version)) return null;
        if (!Uri.TryCreate(page.GetString(), UriKind.Absolute, out var uri) || uri.Scheme != "https" || uri.Host != "github.com" ||
            !uri.IsDefaultPort || uri.UserInfo.Length != 0 || !uri.AbsolutePath.StartsWith($"/{Repository}/releases/tag/", StringComparison.OrdinalIgnoreCase)) return null;
        return new(version, uri);
    }
    public bool IsNewerThan(Version installed) => Normalize(Version) > Normalize(installed);
    private static Version Normalize(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
}
