using System.Diagnostics;
using System.Text.Json;
using NOXdock.Core.Developers;

namespace NOXdock.Infrastructure.Developers;

/// <summary>
/// Tails Claude Code / Codex JSONL transcripts and monitors local Antigravity IDE, Codex, and
/// Claude Code activity so live thinking status, token counts, active tools, and questions
/// appear in real time in NOXdock.
/// </summary>
public sealed class ClaudeSessionTranscriptWatcher : IDisposable
{
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(750);
    private readonly string _projectsRoot;
    private readonly string _antigravityRoot;
    private readonly string _codexRoot;
    private readonly bool _enableProcessAndExternalProbes;
    private readonly Action<DeveloperAgentSession> _onSession;
    private readonly Action<DeveloperApprovalRequest> _onApproval;
    private Timer? _timer;
    private string? _trackedFile;
    private long _lastOffset;
    private string? _lastAskedQuestionId;
    private DateTimeOffset _lastTranscriptEventAt;
    private string? _lastExternalStatusKey;
    private bool _disposed;

    public ClaudeSessionTranscriptWatcher(
        Action<DeveloperAgentSession> onSession,
        Action<DeveloperApprovalRequest> onApproval,
        string? projectsRootOverride = null)
    {
        _onSession = onSession;
        _onApproval = onApproval;
        _enableProcessAndExternalProbes = projectsRootOverride is null;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        _projectsRoot = projectsRootOverride ?? Path.Combine(home, ".claude", "projects");
        _antigravityRoot = Path.Combine(home, ".gemini", "antigravity");
        _codexRoot = Path.Combine(home, ".codex");
    }

    public void Start()
    {
        if (_disposed || _timer is not null)
        {
            return;
        }

        _timer = new Timer(_ => PollTranscript(), null, 400, (int)_pollInterval.TotalMilliseconds);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer?.Dispose();
        _timer = null;
    }

    public void PollTranscript()
    {
        if (_disposed)
        {
            return;
        }

        bool foundTranscriptUpdate = false;
        if (Directory.Exists(_projectsRoot))
        {
            foundTranscriptUpdate = TryTailLatestJsonl(_projectsRoot);
        }

        if (!foundTranscriptUpdate
            && _enableProcessAndExternalProbes
            && DateTimeOffset.Now - _lastTranscriptEventAt > TimeSpan.FromSeconds(8))
        {
            ProbeLiveLocalAiActivity();
        }
    }

    private bool TryTailLatestJsonl(string rootDir)
    {
        try
        {
            var latest = Directory.EnumerateFiles(rootDir, "*.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .Where(f => DateTime.UtcNow - f.LastWriteTimeUtc <= TimeSpan.FromMinutes(10))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null)
            {
                return false;
            }

            if (!string.Equals(_trackedFile, latest.FullName, StringComparison.OrdinalIgnoreCase))
            {
                _trackedFile = latest.FullName;
                _lastOffset = Math.Max(0, latest.Length - 32768);
            }

            if (latest.Length <= _lastOffset)
            {
                return false;
            }

            using var fs = new FileStream(latest.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            fs.Seek(_lastOffset, SeekOrigin.Begin);
            using var reader = new StreamReader(fs);

            bool parsedAny = false;
            while (reader.ReadLine() is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    ProcessTranscriptLine(line);
                    parsedAny = true;
                }
            }

            _lastOffset = fs.Position;
            if (parsedAny)
            {
                _lastTranscriptEventAt = DateTimeOffset.Now;
            }

            return parsedAny;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private void ProbeLiveLocalAiActivity()
    {
        try
        {
            // 1. Check running Claude Code CLI process or Windows Terminal Claude tab
            var claudeProcs = Process.GetProcessesByName("claude");
            if (claudeProcs.Length > 0)
            {
                EmitExternalIfChanged("claude-proc", "Claude Code", "Active in terminal", "Waiting for next tool event or prompt...");
                foreach (var p in claudeProcs)
                {
                    p.Dispose();
                }

                return;
            }

            // 2. Check Antigravity IDE live database WAL activity
            string convDir = Path.Combine(_antigravityRoot, "conversations");
            if (Directory.Exists(convDir))
            {
                var latestWal = Directory.EnumerateFiles(convDir, "*.db-wal")
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();

                if (latestWal is not null)
                {
                    double ageSec = (DateTime.UtcNow - latestWal.LastWriteTimeUtc).TotalSeconds;
                    if (ageSec <= 8)
                    {
                        EmitExternalIfChanged("agy-thinking", "Antigravity IDE", "Thinking & editing...", $"Active conversation updated {ageSec:F0}s ago");
                        return;
                    }
                    else if (ageSec <= 120)
                    {
                        EmitExternalIfChanged("agy-idle", "Antigravity IDE", "Session active", "IDE connected · Waiting for activity");
                        return;
                    }
                }
            }

            // 3. Check Codex CLI / app live WAL activity
            string codexWal = Path.Combine(_codexRoot, "sqlite", "codex.db-wal");
            if (File.Exists(codexWal))
            {
                double ageSec = (DateTime.UtcNow - File.GetLastWriteTimeUtc(codexWal)).TotalSeconds;
                if (ageSec <= 12)
                {
                    EmitExternalIfChanged("codex-active", "Codex", "Working...", $"Codex activity detected {ageSec:F0}s ago");
                }
            }
        }
        catch (Exception)
        {
        }
    }

    private void EmitExternalIfChanged(string key, string agentName, string status, string task)
    {
        if (string.Equals(_lastExternalStatusKey, key, StringComparison.Ordinal))
        {
            return;
        }

        _lastExternalStatusKey = key;
        _onSession(new DeveloperAgentSession("live-ai", agentName, status, task, DateTimeOffset.Now));
    }

    public void ProcessTranscriptLine(string jsonLine)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;
            string? type = root.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;

            if (type == "user")
            {
                _onSession(new DeveloperAgentSession(
                    "claude-live",
                    "Claude Code",
                    "Working...",
                    "Processing your prompt in terminal...",
                    DateTimeOffset.Now));
                return;
            }

            if (type != "assistant" || !root.TryGetProperty("message", out var msg))
            {
                return;
            }

            int? tokens = null;
            if (msg.TryGetProperty("usage", out var usage) && usage.TryGetProperty("output_tokens", out var outTok))
            {
                tokens = outTok.GetInt32();
            }

            if (!msg.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array)
            {
                return;
            }

            foreach (var block in content.EnumerateArray())
            {
                string? bType = block.TryGetProperty("type", out var bt) ? bt.GetString() : null;
                if (bType == "thinking")
                {
                    string thinkingText = block.TryGetProperty("thinking", out var th) ? th.GetString() ?? string.Empty : string.Empty;
                    string snippet = thinkingText.ReplaceLineEndings(" ").Trim();
                    if (snippet.Length > 72)
                    {
                        snippet = snippet[..72] + "...";
                    }

                    string tokLabel = tokens.HasValue ? $"↓ {tokens.Value} tokens · thinking" : "thinking";
                    _onSession(new DeveloperAgentSession(
                        "claude-live",
                        "Claude Code",
                        $"Thinking ({tokLabel})",
                        string.IsNullOrWhiteSpace(snippet) ? "Reasoning through the task..." : snippet,
                        DateTimeOffset.Now,
                        snippet,
                        tokens));
                }
                else if (bType == "tool_use")
                {
                    string toolName = block.TryGetProperty("name", out var nm) ? nm.GetString() ?? "Tool" : "Tool";
                    string toolId = block.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? Guid.NewGuid().ToString("N") : Guid.NewGuid().ToString("N");

                    if (string.Equals(toolName, "AskUserQuestion", StringComparison.OrdinalIgnoreCase)
                        && block.TryGetProperty("input", out var input)
                        && !string.Equals(_lastAskedQuestionId, toolId, StringComparison.Ordinal))
                    {
                        _lastAskedQuestionId = toolId;
                        ParseAskUserQuestion(toolId, input);
                    }
                    else
                    {
                        _onSession(new DeveloperAgentSession(
                            "claude-live",
                            "Claude Code",
                            $"Running {toolName}",
                            $"Claude Code is executing {toolName}...",
                            DateTimeOffset.Now,
                            null,
                            tokens));
                    }
                }
                else if (bType == "text")
                {
                    string text = block.TryGetProperty("text", out var txt) ? txt.GetString() ?? string.Empty : string.Empty;
                    string preview = text.ReplaceLineEndings(" ").Trim();
                    if (preview.Length > 72)
                    {
                        preview = preview[..72] + "...";
                    }

                    if (!string.IsNullOrWhiteSpace(preview))
                    {
                        _onSession(new DeveloperAgentSession(
                            "claude-live",
                            "Claude Code",
                            "Responding",
                            preview,
                            DateTimeOffset.Now,
                            null,
                            tokens));
                    }
                }
            }
        }
        catch (Exception)
        {
        }
    }

    private void ParseAskUserQuestion(string requestId, JsonElement input)
    {
        string questionText = "Claude needs your input";
        List<string> options = [];

        if (input.TryGetProperty("questions", out var questions)
            && questions.ValueKind == JsonValueKind.Array
            && questions.GetArrayLength() > 0)
        {
            var first = questions[0];
            if (first.TryGetProperty("question", out var qEl) && !string.IsNullOrWhiteSpace(qEl.GetString()))
            {
                questionText = qEl.GetString()!;
            }

            if (first.TryGetProperty("options", out var optEl) && optEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var opt in optEl.EnumerateArray())
                {
                    string? label = opt.TryGetProperty("label", out var lEl) ? lEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(label))
                    {
                        options.Add(label);
                    }
                }
            }
        }

        _onApproval(new DeveloperApprovalRequest(
            requestId,
            "Claude Code",
            questionText,
            "Choose an option below or respond in terminal",
            DateTimeOffset.Now,
            options));
    }
}
