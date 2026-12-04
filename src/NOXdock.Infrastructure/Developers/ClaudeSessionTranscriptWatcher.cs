using System.Diagnostics;
using System.Text.Json;
using NOXdock.Core.Developers;

namespace NOXdock.Infrastructure.Developers;

/// <summary>
/// Tails Claude Code / Codex / Antigravity IDE JSONL logs and monitors local AI process/DB activity
/// so live working, thinking, token counts, active tools, and questions stay continuously visible
/// without flickering during multi-step runs.
/// </summary>
public sealed class ClaudeSessionTranscriptWatcher : IDisposable
{
    private static readonly TimeSpan _pollInterval = TimeSpan.FromMilliseconds(750);
    private static readonly TimeSpan _heartbeatInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan _turnSafetyTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan _claudeFinalTextIdleWindow = TimeSpan.FromSeconds(12);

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
    private string? _lastExternalStatusKey;
    private bool _disposed;

    // Continuous turn state prevents notch flicker during multi-second LLM thinking or tool pauses.
    private string? _activeTurnAgent;
    private string _activeTurnStatus = "Working...";
    private string _activeTurnTask = "Processing...";
    private bool _claudeFinalTextPending;
    private DateTimeOffset _activeTurnLastEventAt;
    private DateTimeOffset _lastHeartbeatSentAt;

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

    public void NotifyBridgeActivity(DeveloperAgentSession session)
    {
        ArgumentNullException.ThrowIfNull(session);

        if (session.Status.Contains("Done", StringComparison.OrdinalIgnoreCase)
            || session.Status.Contains("Finished turn", StringComparison.OrdinalIgnoreCase)
            || session.Status.Contains("Idle", StringComparison.OrdinalIgnoreCase))
        {
            ClearActiveTurn();
            return;
        }

        MarkTurnActive(session.AgentName, session.Status, session.CurrentTask, emitNow: false);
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

        if (_enableProcessAndExternalProbes && TryTailLatestAntigravityTranscript())
        {
            foundUpdate = true;
        }

        if (!foundUpdate && MaintainActiveTurnOrExpire())
        {
            return;
        }

        if (!foundUpdate && _enableProcessAndExternalProbes)
        {
            ProbeLiveLocalAiActivity();
        }
    }

    private bool MaintainActiveTurnOrExpire()
    {
        if (_activeTurnAgent is null)
        {
            return false;
        }

        var now = DateTimeOffset.Now;
        var silentFor = now - _activeTurnLastEventAt;

        if (_claudeFinalTextPending && _activeTurnAgent == "Claude Code" && silentFor >= _claudeFinalTextIdleWindow)
        {
            MarkTurnDone("Claude Code", "Done", "Finished responding");
            return true;
        }

        if (_enableProcessAndExternalProbes
            && _activeTurnAgent == "Claude Code"
            && silentFor >= TimeSpan.FromSeconds(6)
            && !IsProcessRunning("claude"))
        {
            ClearActiveTurn();
            return false;
        }

        if (silentFor > _turnSafetyTimeout)
        {
            ClearActiveTurn();
            return false;
        }

        if (now - _lastHeartbeatSentAt >= _heartbeatInterval)
        {
            _lastHeartbeatSentAt = now;
            _onSession(new DeveloperAgentSession(
                "live-ai",
                _activeTurnAgent,
                _activeTurnStatus,
                _activeTurnTask,
                now));
        }

        return true;
    }

    private void MarkTurnActive(
        string agentName,
        string status,
        string task,
        string? thinkingDetail = null,
        int? tokens = null,
        bool emitNow = true)
    {
        var now = DateTimeOffset.Now;
        _activeTurnAgent = agentName;
        _activeTurnStatus = status;
        _activeTurnTask = task;
        _claudeFinalTextPending = false;
        _activeTurnLastEventAt = now;
        _lastHeartbeatSentAt = now;
        _lastExternalStatusKey = $"{agentName}-active";

        if (emitNow)
        {
            _onSession(new DeveloperAgentSession(
                agentName.StartsWith("Antigravity", StringComparison.OrdinalIgnoreCase) ? "antigravity-live" : "claude-live",
                agentName,
                status,
                task,
                now,
                thinkingDetail,
                tokens));
        }
    }

    private void MarkTurnDone(string agentName, string status, string task, int? tokens = null)
    {
        ClearActiveTurn();
        _lastExternalStatusKey = $"{agentName}-done";
        _onSession(new DeveloperAgentSession(
            agentName.StartsWith("Antigravity", StringComparison.OrdinalIgnoreCase) ? "antigravity-live" : "claude-live",
            agentName,
            status,
            task,
            DateTimeOffset.Now,
            null,
            tokens));
    }

    private void ClearActiveTurn()
    {
        _activeTurnAgent = null;
        _claudeFinalTextPending = false;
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

            return latest is not null && TryReadNewLines(latest, ref _trackedClaudeFile, ref _lastClaudeOffset, ProcessTranscriptLine);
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

            return latest is not null && TryReadNewLines(latest, ref _trackedAgyFile, ref _lastAgyOffset, ProcessAntigravityTranscriptLine);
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
            // Only tail recent lines if the transcript was modified in the last 10s; avoid replaying stale history at boot.
            lastOffset = DateTime.UtcNow - file.LastWriteTimeUtc <= TimeSpan.FromSeconds(10)
                ? Math.Max(0, file.Length - 32768)
                : file.Length;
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
            if (TryProbeAntigravityState(out string agyKey, out string agyStatus, out string agyTask))
            {
                EmitExternalIfChanged(agyKey, "Antigravity IDE", agyStatus, agyTask);
                return;
            }

            string codexWal = Path.Combine(_codexRoot, "sqlite", "codex.db-wal");
            if (File.Exists(codexWal))
            {
                double ageSec = (DateTime.UtcNow - File.GetLastWriteTimeUtc(codexWal)).TotalSeconds;
                if (ageSec <= 20)
                {
                    EmitExternalIfChanged("codex-active", "Codex", "Working...", $"Codex activity detected {ageSec:F0}s ago");
                    return;
                }
            }

            if (IsProcessRunning("claude"))
            {
                EmitExternalIfChanged("claude-proc", "Claude Code", "Session open", "Waiting for next tool event or prompt...");
                return;
            }

            EmitExternalIfChanged("all-idle", "AI Bridge", "Idle", "Connected · Listening for Claude, Antigravity, or Codex");
        }
        catch (Exception)
        {
        }
    }

    private static bool IsProcessRunning(string processName)
    {
        var procs = Process.GetProcessesByName(processName);
        try
        {
            return procs.Length > 0;
        }
        finally
        {
            foreach (var p in procs)
            {
                p.Dispose();
            }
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
            var activeWal = Directory.EnumerateFiles(_antigravityConvRoot, "*.db-wal")
                .Select(p => new FileInfo(p))
                .Where(f => f.Length > 4096)
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (activeWal is not null)
            {
                newestWriteUtc = activeWal.LastWriteTimeUtc;
                newestLabel = "conversation WAL";
            }
        }

        if (Directory.Exists(_antigravityBrainRoot))
        {
            var latestTranscript = Directory.EnumerateFiles(_antigravityBrainRoot, "transcript.jsonl", SearchOption.AllDirectories)
                .Select(p => new FileInfo(p))
                .OrderByDescending(f => f.LastWriteTimeUtc)
                .FirstOrDefault();

            if (latestTranscript is not null
                && latestTranscript.LastWriteTimeUtc > newestWriteUtc
                && IsOpenAntigravityTurnFile(latestTranscript.FullName))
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
        if (ageSec <= 12)
        {
            key = "agy-working";
            status = "Working...";
            task = $"Antigravity IDE active ({newestLabel} · {ageSec:F0}s ago)";
            return true;
        }

        return false;
    }

    private static bool IsOpenAntigravityTurnFile(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            long seekStart = Math.Max(0, fs.Length - 8192);
            fs.Seek(seekStart, SeekOrigin.Begin);
            using var reader = new StreamReader(fs);
            string? lastLine = null;
            while (reader.ReadLine() is { } line)
            {
                if (!string.IsNullOrWhiteSpace(line))
                {
                    lastLine = line;
                }
            }

            return IsOpenAntigravityTurnLine(lastLine);
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool IsOpenAntigravityTurnLine(string? jsonLine)
    {
        if (string.IsNullOrWhiteSpace(jsonLine))
        {
            return false;
        }

        try
        {
            using var doc = JsonDocument.Parse(jsonLine);
            var root = doc.RootElement;
            string? type = root.TryGetProperty("type", out var tEl) ? tEl.GetString() : null;
            string? status = root.TryGetProperty("status", out var sEl) ? sEl.GetString() : null;

            if (type is "USER_INPUT" or "GENERIC")
            {
                return true;
            }

            if (type == "PLANNER_RESPONSE")
            {
                bool hasTools = root.TryGetProperty("tool_calls", out var tc)
                    && tc.ValueKind == JsonValueKind.Array
                    && tc.GetArrayLength() > 0;
                return hasTools || !string.Equals(status, "DONE", StringComparison.OrdinalIgnoreCase);
            }
        }
        catch (Exception)
        {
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
                MarkTurnActive("Antigravity IDE", "Working...", "Processing your prompt...");
                return;
            }

            if (type == "GENERIC")
            {
                string genStatus = string.Equals(status, "RUNNING", StringComparison.OrdinalIgnoreCase)
                    ? "Running command..."
                    : "Thinking...";
                MarkTurnActive("Antigravity IDE", genStatus, "Executing tool step...");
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
                    MarkTurnActive("Antigravity IDE", $"Running {toolName}{tokSuffix}", $"Antigravity is calling {toolName}...", tokens: tokens);
                    return;
                }

                if (string.Equals(status, "DONE", StringComparison.OrdinalIgnoreCase))
                {
                    string tokSuffix = tokens.HasValue ? $" · {tokens.Value} tok" : string.Empty;
                    MarkTurnDone("Antigravity IDE", $"Done{tokSuffix}", "Finished responding", tokens);
                    return;
                }

                MarkTurnActive(
                    "Antigravity IDE",
                    "Thinking...",
                    tokens.HasValue ? $"↓ {tokens.Value} tokens · thinking" : "Generating response...",
                    tokens: tokens);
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
                MarkTurnActive("Claude Code", "Working...", "Processing your prompt in terminal...");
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
                    MarkTurnActive(
                        "Claude Code",
                        $"Thinking ({tokLabel})",
                        string.IsNullOrWhiteSpace(snippet) ? "Reasoning through the task..." : snippet,
                        snippet,
                        tokens);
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
                        MarkTurnActive("Claude Code", $"Running {toolName}", $"Claude Code is executing {toolName}...", tokens: tokens);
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
                        MarkTurnActive("Claude Code", "Responding", preview, tokens: tokens);
                        _claudeFinalTextPending = true;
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
