using NOXdock.Infrastructure.Logging;
using NOXdock.Infrastructure.Persistence;
using NOXdock.Infrastructure.Updates;
using Xunit;

namespace NOXdock.Infrastructure.Tests;

public sealed class PersistenceAndLoggingTests
{
    private sealed record SampleConfig(int Version, string Name);

    [Fact]
    public void AtomicJsonFileStore_SavesLoadsAndBacksUpCorruptFiles()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"noxdock-test-{Guid.NewGuid():N}");
        string filePath = Path.Combine(tempDir, "sample.json");

        try
        {
            AtomicJsonFileStore.SaveAtomic(filePath, new SampleConfig(1, "NOXdock"));
            var loaded = AtomicJsonFileStore.Load<SampleConfig>(filePath);
            Assert.NotNull(loaded);
            Assert.Equal("NOXdock", loaded.Name);

            File.WriteAllText(filePath, "{ invalid json");
            var corruptResult = AtomicJsonFileStore.Load<SampleConfig>(filePath);
            Assert.Null(corruptResult);
            Assert.True(File.Exists($"{filePath}.corrupt"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void RedactingFileLoggerProvider_RedactsTokensAndQueryStrings()
    {
        string input = "Connecting token=supersecret123 https://cal.example.com/feed.ics?secret=abc";
        string redacted = RedactingFileLoggerProvider.RedactSensitiveText(input);

        Assert.DoesNotContain("supersecret123", redacted, StringComparison.Ordinal);
        Assert.DoesNotContain("abc", redacted, StringComparison.Ordinal);
        Assert.Contains("[REDACTED]", redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void GitHubReleaseUpdateService_DetectsNewerVersionAndParsesAsset()
    {
        Assert.True(GitHubReleaseUpdateService.IsNewerVersion("v0.1.3", "v0.1.2"));
        Assert.False(GitHubReleaseUpdateService.IsNewerVersion("v0.1.2", "v0.1.2"));

        const string json = /*lang=json,strict*/ """
            {
              "tag_name": "v0.1.3",
              "html_url": "https://github.com/Dishant-Gotis/NOXdock/releases/tag/v0.1.3",
              "assets": [
                {
                  "name": "NOXdock(v0.1.3)-setup.exe",
                  "browser_download_url": "https://github.com/Dishant-Gotis/NOXdock/releases/download/v0.1.3/NOXdock(v0.1.3)-setup.exe"
                }
              ]
            }
            """;

        var result = GitHubReleaseUpdateService.ParseLatestReleaseJson(json, "v0.1.2");
        Assert.True(result.UpdateAvailable);
        Assert.Equal("NOXdock(v0.1.3)-setup.exe", result.AssetName);
        Assert.Contains("v0.1.3", result.DownloadUrl, StringComparison.Ordinal);
    }
}
