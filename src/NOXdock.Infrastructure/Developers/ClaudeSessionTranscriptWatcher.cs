using System.Diagnostics;
using System.Text.Json;
using NOXdock.Core.Developers;

namespace NOXdock.Infrastructure.Developers;

/// <summary>
/// Tails Claude Code / Codex / Antigravity IDE JSONL logs and monitors local AI process/DB activity
/// so live working, thinking, token counts, active tools, and questions appear in real time in NOXdock.
/// </summary>
public sealed class ClaudeSessionTranscriptWatcher : IDisposable
{
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(750);
    private readonly string _projectsRoot;
    private readonly string _antigravityBrainRoot;
    private readonly string _antigravityConvRoot;
    private readonly string _codexRoot;
    private readonly bool _enableProcessAndExternalProbes;
    private readonly Action<DeveloperAgentSession> _onSession;
    private readonly Action<DeveloperApprovalRequest> _onApproval;
    private Timer? _timer;
    private string? _trackedClaudeFile;
    private long _lastClaudeOffset;
    private string? _trackedAgyFile;
    private long _lastAgyOffset;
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
        _antigravityBrainRoot = Path.Combine(home, ".gemini", "antigravity", "brain");
        _antigravityConvRoot = Path.Combine(home, ".gemini", "antigravity", "conversations");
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

        bool foundUpdate = false;
        if (Directory.Exists(_projectsRoot))
        {
            foundUpdate = TryTailLatestClaudeJsonl(_projectsRoot);
        }

        if (_enableProcessAndExternalProbes)
        {
            if (TryTailLatestAntigravityTranscript())
            {
                foundUpdate = true;
            }

            if (!foundUpdate && DateTimeOffset.Now - _lastTranscriptEventAt > TimeSpan.FromSeconds(4))
            {
                ProbeLiveLocalAiActivity();
            }
        }
    }

    private bool TryTailLatestClaudeJsonl(string rootDir)
    {
        try
        {
            var latest = Directory.EnumerateFiles(rootDir, "*.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .Where(f => DateTime.UtcNow - f.LastWriteTimeUtc <= TimeSpan.FromMinutes(10))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null || !TryReadNewLines(latest, ref _trackedClaudeFile, ref _lastClaudeOffset, ProcessTranscriptLine))
            {
                return false;
            }

            _lastTranscriptEventAt = DateTimeOffset.Now;
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private bool TryTailLatestAntigravityTranscript()
    {
        try
        {
            if (!Directory.Exists(_antigravityBrainRoot))
            {
                return false;
            }

            var latest = Directory.EnumerateFiles(_antigravityBrainRoot, "transcript.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .Where(f => DateTime.UtcNow - f.LastWriteTimeUtc <= TimeSpan.FromMinutes(5))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latest is null)
            {
                return false;
            }

            bool parsed = TryReadNewLines(latest, ref _trackedAgyFile, ref _lastAgyOffset, ProcessAntigravityTranscriptLine);
            if (parsed)
            {
                _lastTranscriptEventAt = DateTimeOffset.Now;
                return true;
            }

            return false;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool TryReadNewLines(
        FileInfo file,
        ref string? trackedPath,
        ref long lastOffset,
        Action<string> lineHandler)
    {
        if (!string.Equals(trackedPath, file.FullName, StringComparison.OrdinalIgnoreCase))
        {
            trackedPath = file.FullName;
            lastOffset = Math.Max(0, file.Length - 32768);
        }

        if (file.Length <= lastOffset)
        {
            return false;
        }

        using var fs = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        fs.Seek(lastOffset, SeekOrigin.Begin);
        using var reader = new StreamReader(fs);

        bool parsedAny = false;
        while (reader.ReadLine() is { } line)
        {
            if (!string.IsNullOrWhiteSpace(line))
            {
                lineHandler(line);
                parsedAny = true;
            }
        }

        lastOffset = fs.Position;
        return parsedAny;
    }

    private void ProbeLiveLocalAiActivity()
    {
        try
        {
            // 1. Antigravity IDE live activity via transcript tail age, WAL/SHM/DB, or open turn status
            if (TryProbeAntigravityState(out string agyKey, out string agyStatus, out string agyTask))
            {
                EmitExternalIfChanged(agyKey, "Antigravity IDE", agyStatus, agyTask);
                return;
            }

            // 2. Codex CLI / app live WAL or session JSONL activity
            string codexWal = Path.Combine(_codexRoot, "sqlite", "codex.db-wal");
            if (File.Exists(codexWal))
            {
                double ageSec = (DateTime.UtcNow - File.GetLastWriteTimeUtc(codexWal)).TotalSeconds;
                if (ageSec <= 10)
                {
                    EmitExternalIfChanged("codex-active", "Codex", "Working...", $"Codex activity detected {ageSec:F0}s ago");
                    return;
                }
            }

            // 3. Running Claude Code CLI process (lowest priority so idle Claude tabs don't shadow active IDE/Codex)
            var claudeProcs = Process.GetProcessesByName("claude");
            try
            {
                if (claudeProcs.Length > 0)
                {
                    EmitExternalIfChanged("claude-proc", "Claude Code", "Session open", "Waiting for next tool event or prompt...");
                    return;
                }
            }
            finally
            {
                foreach (var p in claudeProcs)
                {
                    p.Dispose();
                }
            }

            // 4. Everything is quiet again -> transition to Idle so collapsed notch clears cleanly
            EmitExternalIfChanged("all-idle", "AI Bridge", "Idle", "Connected · Listening for Claude, Antigravity, or Codex");
        }
        catch (Exception)
        {
        }
    }

    private bool TryProbeAntigravityState(out string key, out string status, out string task)
    {
        key = string.Empty;
        status = string.Empty;
        task = string.Empty;

        var newestWriteUtc = DateTime.MinValue;
        string newestLabel = string.Empty;

        if (Directory.Exists(_antigravityConvRoot))
        {
            foreach (string ext in (string[])["*.db-wal", "*.db-shm", "*.db"])
            {
                var latestDb = Directory.EnumerateFiles(_antigravityConvRoot, ext)
                    .Select(p => new FileInfo(p))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .FirstOrDefault();
                if (latestDb is not null && latestDb.LastWriteTimeUtc > newestWriteUtc)
                {
                    newestWriteUtc = latestDb.LastWriteTimeUtc;
                    newestLabel = "conversation state";
                }
            }
        }

        if (Directory.Exists(_antigravityBrainRoot))
        {
            var latestTranscript = Directory.EnumerateFiles(_antigravityBrainRoot, "transcript.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestTranscript is not null && latestTranscript.LastWriteTimeUtc > newestWriteUtc)
            {
                newestWriteUtc = latestTranscript.LastWriteTimeUtc;
                newestLabel = "transcript";
            }
        }

        if (newestWriteUtc == DateTime.MinValue)
        {
            return false;
        }

        double ageSec = (DateTime.UtcNow - newestWriteUtc).TotalSeconds;
        if (ageSec <= 8)
        {
            key = "agy-working";
            status = "Working...";
            task = $"Antigravity IDE active ({newestLabel} · {ageSec:F0}s ago)";
            return true;
        }

        return false;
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

    public void ProcessAntigravityTranscriptLine(string jsonLine)
    {
        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;
            string? type = root.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            string? status = root.TryGetProperty("status", out var sEl) ? sEl.GetString() : null;

            int? tokens = root.TryGetProperty("output_tokens", out var ot) && ot.ValueKind == JsonValueKind.Number
                ? ot.GetInt32()
                : null;

            if (type == "USER_INPUT")
            {
                _lastExternalStatusKey = "agy-working";
                _onSession(new DeveloperAgentSession(
                    "antigravity-live",
                    "Antigravity IDE",
                    "Working...",
                    "Processing your prompt...",
                    DateTimeOffset.Now));
                return;
            }

            if (type == "GENERIC")
            {
                string genStatus = string.Equals(status, "RUNNING", StringComparison.OrdinalIgnoreCase)
                    ? "Running command..."
                    : "Thinking...";
                _lastExternalStatusKey = "agy-working";
                _onSession(new DeveloperAgentSession(
                    "antigravity-live",
                    "Antigravity IDE",
                    genStatus,
                    "Executing tool step...",
                    DateTimeOffset.Now));
                return;
            }

            if (type == "PLANNER_RESPONSE")
            {
                string? toolName = null;
                if (root.TryGetProperty("tool_calls", out var tc)
                    && tc.ValueKind == JsonValueKind.Array
                    && tc.GetArrayLength() > 0)
                {
                    toolName = tc[0].TryGetProperty("name", out var nm) ? nm.GetString() : "tool";
                }

                if (!string.IsNullOrWhiteSpace(toolName))
                {
                    string tokSuffix = tokens.HasValue ? $" · ↓ {tokens.Value} tok" : string.Empty;
                    _lastExternalStatusKey = "agy-working";
                    _onSession(new DeveloperAgentSession(
                        "antigravity-live",
                        "Antigravity IDE",
                        $"Running {toolName}{tokSuffix}",
                        $"Antigravity is calling {toolName}...",
                        DateTimeOffset.Now,
                        null,
                        tokens));
                    return;
                }

                if (string.Equals(status, "DONE", StringComparison.OrdinalIgnoreCase))
                {
                    string tokSuffix = tokens.HasValue ? $" · {tokens.Value} tok" : string.Empty;
                    _lastExternalStatusKey = "agy-done";
                    _onSession(new DeveloperAgentSession(
                        "antigravity-live",
                        "Antigravity IDE",
                        $"Done{tokSuffix}",
                        "Finished responding",
                        DateTimeOffset.Now,
                        null,
                        tokens));
                    return;
                }

                _lastExternalStatusKey = "agy-working";
                _onSession(new DeveloperAgentSession(
                    "antigravity-live",
                    "Antigravity IDE",
                    "Thinking...",
                    tokens.HasValue ? $"↓ {tokens.Value} tokens · thinking" : "Generating response...",
                    DateTimeOffset.Now,
                    null,
                    tokens));
            }
        }
        catch (Exception)
        {
        }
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
                _lastExternalStatusKey = "claude-working";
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

                    string tokLabel = tokens.HasValue ? $"↓ {tokens.Value} tokens · thinking" : "Thinking";
                    _lastExternalStatusKey = "claude-thinking";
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
                        _lastExternalStatusKey = "claude-tool";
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
                        _lastExternalStatusKey = "claude-done";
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
            options.Count > 0 ? options : null));
    }
}
