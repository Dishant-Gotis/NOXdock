using NOXdock.Infrastructure.Logging;
using NOXdock.Infrastructure.Persistence;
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
}
