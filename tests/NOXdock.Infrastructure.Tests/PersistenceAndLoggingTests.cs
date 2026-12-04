using NOXdock.Infrastructure.Developers;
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

    [Fact]
    public async Task NamedPipeDeveloperBridge_HandlesTwoWayApprovalAndAskFallbackAsync()
    {
        // Fail-safe "ask" when no server is listening
        var ct = TestContext.Current.CancellationToken;
        var fallback = await NamedPipeDeveloperBridge.SendBridgeRequestAsync(
            $"NOXdock_Test_Missing_{Guid.NewGuid():N}",
            "approval",
            "Claude Code",
            "Run test",
            cancellationToken: ct);
        Assert.Equal("ask", fallback.Decision);

        // Live two-way handshake over current-user Named Pipe
        string pipeName = $"NOXdock_Test_Bridge_{Guid.NewGuid():N}";
        using var bridge = new NamedPipeDeveloperBridge(pipeName);
        bridge.ApprovalRequested += req => _ = bridge.RespondToApprovalAsync(req.RequestId, "allow", "Looks good");
        await bridge.StartAsync(ct);

        var decision = await NamedPipeDeveloperBridge.SendBridgeRequestAsync(pipeName, "approval", "Claude Code", "Apply patch", cancellationToken: ct);
        Assert.Equal("allow", decision.Decision);
        Assert.Equal("Looks good", decision.ReplyText);
    }

    [Fact]
    public void AgentHookInstaller_InstallsAndRemovesClaudeHookCleanly()
    {
        string tempProfile = Path.Combine(Path.GetTempPath(), $"noxdock-claude-{Guid.NewGuid():N}");
        try
        {
            Assert.False(AgentHookInstaller.IsClaudeHookInstalled(tempProfile));
            Assert.True(AgentHookInstaller.InstallClaudeHook(@"C:\Apps\NOXdock.App.exe", tempProfile));
            Assert.True(AgentHookInstaller.IsClaudeHookInstalled(tempProfile));

            AgentHookInstaller.RemoveClaudeHook(tempProfile);
            Assert.False(AgentHookInstaller.IsClaudeHookInstalled(tempProfile));

            Assert.True(AgentHookInstaller.InstallAntigravityMcp(@"C:\Apps\NOXdock.App.exe", tempProfile));
            Assert.True(File.Exists(AgentHookInstaller.GetAntigravityMcpPath(tempProfile)));

            Assert.True(AgentHookInstaller.InstallCodexMcp(@"C:\Apps\NOXdock.App.exe", tempProfile));
            Assert.True(AgentHookInstaller.IsCodexMcpInstalled(tempProfile));
            AgentHookInstaller.RemoveCodexMcp(tempProfile);
            Assert.False(AgentHookInstaller.IsCodexMcpInstalled(tempProfile));
        }
        finally
        {
            if (Directory.Exists(tempProfile))
            {
                Directory.Delete(tempProfile, recursive: true);
            }
        }
    }

    [Fact]
    public void ClaudeSessionTranscriptWatcher_ParsesThinkingAndAskUserQuestionOptions()
    {
        Core.Developers.DeveloperAgentSession? lastSession = null;
        Core.Developers.DeveloperApprovalRequest? lastQuestion = null;

        using var watcher = new ClaudeSessionTranscriptWatcher(
            s => lastSession = s,
            q => lastQuestion = q,
            Path.Combine(Path.GetTempPath(), $"noxdock-none-{Guid.NewGuid():N}"));

        watcher.ProcessTranscriptLine(/*lang=json,strict*/ """
            {"type":"assistant","message":{"usage":{"output_tokens":483},"content":[{"type":"thinking","thinking":"Inspecting project structure"}]}}
            """);

        Assert.NotNull(lastSession);
        Assert.Contains("483 tokens", lastSession.Status, StringComparison.Ordinal);

        watcher.ProcessTranscriptLine(/*lang=json,strict*/ """
            {"type":"assistant","message":{"content":[{"type":"tool_use","id":"q1","name":"AskUserQuestion","input":{"questions":[{"question":"Which would you like to do next?","options":[{"label":"Build something new"},{"label":"Help with an existing task"}]}]}}]}}
            """);

        Assert.NotNull(lastQuestion);
        Assert.Equal("Which would you like to do next?", lastQuestion.Summary);
        Assert.Equal(2, lastQuestion.Options!.Count);

        watcher.ProcessAntigravityTranscriptLine(/*lang=json,strict*/ """
            {"type":"PLANNER_RESPONSE","status":"DONE","output_tokens":142,"tool_calls":[{"name":"run_command"}]}
            """);
        Assert.Equal("Antigravity IDE", lastSession!.AgentName);
        Assert.Contains("run_command", lastSession.Status, StringComparison.Ordinal);

        watcher.ProcessAntigravityTranscriptLine(/*lang=json,strict*/ """
            {"type":"PLANNER_RESPONSE","status":"DONE","output_tokens":95}
            """);
        Assert.Contains("Done", lastSession.Status, StringComparison.Ordinal);

        // Open turn stays continuously active across empty polls until final Done/Stop.
        List<Core.Developers.DeveloperAgentSession> events = [];
        using var continuityWatcher = new ClaudeSessionTranscriptWatcher(
            events.Add,
            _ => { },
            Path.Combine(Path.GetTempPath(), $"noxdock-none-{Guid.NewGuid():N}"));

        continuityWatcher.ProcessAntigravityTranscriptLine(/*lang=json,strict*/ """{"type":"USER_INPUT"}""");
        continuityWatcher.PollTranscript();
        continuityWatcher.PollTranscript();

        Assert.DoesNotContain(events, s => s.Status.Contains("Idle", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("Working", events[^1].Status, StringComparison.Ordinal);

        continuityWatcher.NotifyBridgeActivity(new Core.Developers.DeveloperAgentSession(
            "hook-1", "Claude Code", "Done", "Finished turn", DateTimeOffset.Now));
        continuityWatcher.ProcessTranscriptLine(/*lang=json,strict*/ """{"type":"user"}""");
        Assert.Equal("Claude Code", events[^1].AgentName);

        Assert.True(ClaudeSessionTranscriptWatcher.IsOpenAntigravityTurnLine(/*lang=json,strict*/ """{"type":"USER_INPUT"}"""));
        Assert.True(ClaudeSessionTranscriptWatcher.IsOpenAntigravityTurnLine(/*lang=json,strict*/ """{"type":"PLANNER_RESPONSE","status":"DONE","tool_calls":[{"name":"run_command"}]}"""));
        Assert.False(ClaudeSessionTranscriptWatcher.IsOpenAntigravityTurnLine(/*lang=json,strict*/ """{"type":"PLANNER_RESPONSE","status":"DONE"}"""));
    }

    [Fact]
    public void GitHubReleaseUpdateService_CleanupDownloadedUpdates_DeletesCachedSetupExe()
    {
        string tempUpdatesDir = Path.Combine(Path.GetTempPath(), $"noxdock-updates-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempUpdatesDir);
        try
        {
            string fakeExe = Path.Combine(tempUpdatesDir, "NOXdock(v0.1.3)-setup.exe");
            File.WriteAllText(fakeExe, "dummy");
            Assert.True(File.Exists(fakeExe));

            GitHubReleaseUpdateService.CleanupDownloadedUpdates(tempUpdatesDir);

            Assert.False(File.Exists(fakeExe));
            Assert.False(Directory.Exists(tempUpdatesDir));
        }
        finally
        {
            if (Directory.Exists(tempUpdatesDir))
            {
                Directory.Delete(tempUpdatesDir, recursive: true);
            }
        }
    }
}
