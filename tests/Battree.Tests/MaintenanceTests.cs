using Battree.Core;

namespace Battree.Tests;

public sealed class MaintenanceTests
{
    private static string Release(string tag, string url = "https://github.com/NguyenHuuCuongK18/Battree/releases/tag/v1.2.0", bool draft = false, bool prerelease = false)
        => System.Text.Json.JsonSerializer.Serialize(new { tag_name = tag, html_url = url, draft, prerelease });
    [Fact]
    public void UpdateVersionsUseNumericOrderingAndNormalizeMissingRevision()
    {
        Assert.True(ReleaseUpdate.Parse(Release("v1.10.0"))!.IsNewerThan(new(1, 9, 9)));
        Assert.False(ReleaseUpdate.Parse(Release("1.1.0"))!.IsNewerThan(new(1, 1, 0, 0)));
        Assert.False(ReleaseUpdate.Parse(Release("v1.0.0"))!.IsNewerThan(new(1, 1, 0)));
    }
    [Theory]
    [InlineData("v1.2.0-beta")] [InlineData("nightly")] [InlineData("1.2.0+build")] [InlineData("-1.2.0")]
    public void NonStableTagsAreIgnored(string tag) => Assert.Null(ReleaseUpdate.Parse(Release(tag)));
    [Fact]
    public void DraftsPrereleasesAndIncompleteResponsesAreIgnored()
    {
        Assert.Null(ReleaseUpdate.Parse(Release("v1.2.0", draft: true)));
        Assert.Null(ReleaseUpdate.Parse(Release("v1.2.0", prerelease: true)));
        Assert.Null(ReleaseUpdate.Parse("{}"));
        Assert.Null(ReleaseUpdate.Parse("[]"));
    }
    [Theory]
    [InlineData("http://github.com/NguyenHuuCuongK18/Battree/releases/tag/v1.2.0")]
    [InlineData("https://evil.example/NguyenHuuCuongK18/Battree/releases/tag/v1.2.0")]
    [InlineData("https://github.com/other/repo/releases/tag/v1.2.0")]
    [InlineData("file:///C:/installer.exe")]
    public void UpdateLinksAreRestrictedToTheProjectsHttpsReleases(string url)
        => Assert.Null(ReleaseUpdate.Parse(Release("v1.2.0", url)));
    [Fact]
    public void RepeatedErrorsAreSuppressedPerDeviceAndSummarizedAfterFifteenMinutes()
    {
        var filter = new RepeatLogFilter(); var now = DateTimeOffset.UtcNow;
        Assert.True(filter.ShouldWrite("mouse unavailable", now, out _));
        for (var i = 1; i < 15; i++) Assert.False(filter.ShouldWrite("mouse unavailable", now.AddMinutes(i), out _));
        Assert.True(filter.ShouldWrite("headset unavailable", now.AddMinutes(2), out _));
        Assert.True(filter.ShouldWrite("mouse unavailable", now.AddMinutes(15), out var suppressed));
        Assert.Equal(14, suppressed);
        filter.Clear();
        Assert.True(filter.ShouldWrite("mouse unavailable", now.AddMinutes(16), out _));
    }
    [Fact]
    public void LogsRotateAndRemainBoundedEvenWithHugeUnicodeMessages()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Battree-log-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path = Path.Combine(directory, "Battree.log");
            var log = new RollingLog(path, 1024);
            File.WriteAllText(path, new string('x', 10000)); // oversized legacy file
            for (var i = 0; i < 100; i++) log.Write(new string('界', 5000));
            Assert.True(new FileInfo(path).Length <= 1024);
            Assert.True(new FileInfo(path + ".1").Length <= 1024);
            Assert.Equal(2, Directory.GetFiles(directory).Length);
            log.Clear();
            Assert.Equal(0, new FileInfo(path).Length);
            Assert.False(File.Exists(path + ".1"));
        }
        finally { Directory.Delete(directory, true); }
    }
}
