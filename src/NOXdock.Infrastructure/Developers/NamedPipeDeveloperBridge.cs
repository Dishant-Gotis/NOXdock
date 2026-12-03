using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using NOXdock.Core.Developers;

namespace NOXdock.Infrastructure.Developers;

/// <summary>
/// Current-user Named Pipe server + <c>--hook</c> / <c>--mcp</c> stdio bridge implementing
/// the two-way AI agent handshake with <c>"ask"</c> fail-safe fallback.
/// </summary>
public sealed class NamedPipeDeveloperBridge : IDeveloperActivityProvider
{
    private const int MaxPayloadBytes = 64 * 1024;
    private static readonly TimeSpan _approvalTimeout = TimeSpan.FromSeconds(20);
    private static readonly Encoding _utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _pipeName;
    private readonly ConcurrentDictionary<string, DeveloperAgentSession> _sessions = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<DeveloperApprovalDecision>> _pendingTcs = new(StringComparer.Ordinal);
    private ClaudeSessionTranscriptWatcher? _transcriptWatcher;
    private CancellationTokenSource? _cts;
    private bool _disposed;

    public NamedPipeDeveloperBridge(string? pipeName = null)
    {
        string userSuffix = Environment.UserName.Replace(' ', '_');
        _pipeName = pipeName ?? $"NOXdock_DevBridge_{userSuffix}";
    }

    public event Action<DeveloperAgentSession>? SessionUpdated;

    public event Action<DeveloperApprovalRequest>? ApprovalRequested;

    public IReadOnlyList<DeveloperAgentSession> ActiveSessions => [.. _sessions.Values.OrderByDescending(s => s.UpdatedAt)];

    public DeveloperApprovalRequest? PendingApproval { get; private set; }

    public Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _cts is not null)
        {
            return Task.CompletedTask;
        }

        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var ct = _cts.Token;

        _transcriptWatcher = new ClaudeSessionTranscriptWatcher(
            session =>
            {
                _sessions[session.SessionId] = session;
                SessionUpdated?.Invoke(session);
            },
            req =>
            {
                PendingApproval = req;
                ApprovalRequested?.Invoke(req);
            });
        _transcriptWatcher.Start();

        _ = Task.Run(() => AcceptLoopAsync(ct), ct);
        return Task.CompletedTask;
    }

    public Task RespondToApprovalAsync(string requestId, string decision, string? replyText = null)
    {
        if (PendingApproval?.RequestId == requestId)
        {
            PendingApproval = null;
        }

        if (_pendingTcs.TryRemove(requestId, out var tcs))
        {
            tcs.TrySetResult(new DeveloperApprovalDecision(requestId, decision, replyText));
        }

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _transcriptWatcher?.Dispose();
        _transcriptWatcher = null;
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = null;

        foreach (var kvp in _pendingTcs)
        {
            kvp.Value.TrySetResult(new DeveloperApprovalDecision(kvp.Key, "ask", null));
        }

        _pendingTcs.Clear();
    }

    private async Task AcceptLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var server = new NamedPipeServerStream(
                    _pipeName,
                    PipeDirection.InOut,
                    NamedPipeServerStream.MaxAllowedServerInstances,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await server.WaitForConnectionAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(server, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception)
            {
                await Task.Delay(250, ct).ConfigureAwait(false);
            }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream server, CancellationToken ct)
    {
        await using (server.ConfigureAwait(false))
        {
            try
            {
                using var reader = new StreamReader(server, _utf8NoBom, leaveOpen: true);
                await using var writer = new StreamWriter(server, _utf8NoBom, leaveOpen: true) { AutoFlush = true };

                string? line = await reader.ReadLineAsync(ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(line) || Encoding.UTF8.GetByteCount(line) > MaxPayloadBytes)
                {
                    return;
                }

                var msg = JsonSerializer.Deserialize<BridgeMessage>(line, _jsonOptions);
                if (msg is null)
                {
                    return;
                }

                if (string.Equals(msg.Kind, "status", StringComparison.OrdinalIgnoreCase))
                {
                    var session = new DeveloperAgentSession(
                        msg.SessionId ?? Guid.NewGuid().ToString("N"),
                        msg.AgentName ?? "AI Agent",
                        msg.Status ?? "Running",
                        msg.Summary ?? "Working...",
                        DateTimeOffset.Now);
                    _sessions[session.SessionId] = session;
                    _transcriptWatcher?.NotifyBridgeActivity(session);
                    SessionUpdated?.Invoke(session);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(new DeveloperApprovalDecision(session.SessionId, "ok"), _jsonOptions)).ConfigureAwait(false);
                    return;
                }

                if (string.Equals(msg.Kind, "approval", StringComparison.OrdinalIgnoreCase))
                {
                    string reqId = msg.RequestId ?? Guid.NewGuid().ToString("N");
                    var req = new DeveloperApprovalRequest(
                        reqId,
                        msg.AgentName ?? "AI Agent",
                        msg.Summary ?? "Approval requested",
                        msg.ActionDetail ?? string.Empty,
                        DateTimeOffset.Now,
                        msg.Options);

                    var tcs = new TaskCompletionSource<DeveloperApprovalDecision>(TaskCreationOptions.RunContinuationsAsynchronously);
                    _pendingTcs[reqId] = tcs;
                    PendingApproval = req;
                    ApprovalRequested?.Invoke(req);

                    using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    timeoutCts.CancelAfter(_approvalTimeout);
                    await using var reg = timeoutCts.Token.Register(() =>
                    {
                        if (_pendingTcs.TryRemove(reqId, out var pending))
                        {
                            if (PendingApproval?.RequestId == reqId)
                            {
                                PendingApproval = null;
                            }

                            pending.TrySetResult(new DeveloperApprovalDecision(reqId, "ask"));
                        }
                    });

                    var decision = await tcs.Task.ConfigureAwait(false);
                    await writer.WriteLineAsync(JsonSerializer.Serialize(decision, _jsonOptions)).ConfigureAwait(false);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    public static async Task<DeveloperApprovalDecision> SendBridgeRequestAsync(
        string? pipeName,
        string kind,
        string agentName,
        string summary,
        string? actionDetail = null,
        IReadOnlyList<string>? options = null,
        string status = "Active",
        CancellationToken cancellationToken = default)
    {
        string userSuffix = Environment.UserName.Replace(' ', '_');
        string targetPipe = pipeName ?? $"NOXdock_DevBridge_{userSuffix}";
        string reqId = Guid.NewGuid().ToString("N");

        try
        {
            using var client = new NamedPipeClientStream(".", targetPipe, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            await client.ConnectAsync(1500, cancellationToken).ConfigureAwait(false);

            using var reader = new StreamReader(client, _utf8NoBom, leaveOpen: true);
            await using var writer = new StreamWriter(client, _utf8NoBom, leaveOpen: true) { AutoFlush = true };

            var payload = new BridgeMessage(kind, reqId, reqId, agentName, status, summary, actionDetail, options);
            await writer.WriteLineAsync(JsonSerializer.Serialize(payload, _jsonOptions)).ConfigureAwait(false);

            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readCts.CancelAfter(_approvalTimeout);
            string? responseLine = await reader.ReadLineAsync(readCts.Token).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(responseLine))
            {
                var decision = JsonSerializer.Deserialize<DeveloperApprovalDecision>(responseLine, _jsonOptions);
                if (decision is not null)
                {
                    return decision;
                }
            }
        }
        catch (Exception)
        {
        }

        // Fail-safe fallback per ADR-009: never block or auto-approve on disconnect/timeout.
        return new DeveloperApprovalDecision(reqId, "ask");
    }

    public static async Task<int> RunHookModeAsync()
    {
        string stdin = await Console.In.ReadToEndAsync().ConfigureAwait(false);
        var (kind, eventName, status, summary, options) = ParseClaudeHookStdin(stdin);

        var decision = await SendBridgeRequestAsync(null, kind, "Claude Code", summary, status, options, status).ConfigureAwait(false);
        if (string.Equals(eventName, "PreToolUse", StringComparison.OrdinalIgnoreCase)
            || string.Equals(eventName, "PermissionRequest", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                hookSpecificOutput = new
                {
                    hookEventName = eventName,
                    permissionDecision = decision.Decision is "allow" or "deny" ? decision.Decision : "ask",
                    permissionDecisionReason = decision.ReplyText ?? string.Empty
                }
            }, _jsonOptions));
        }
        else
        {
            Console.WriteLine(JsonSerializer.Serialize(new { decision = decision.Decision, reply = decision.ReplyText }, _jsonOptions));
        }

        return 0;
    }

    private static (string Kind, string EventName, string Status, string Summary, IReadOnlyList<string>? Options) ParseClaudeHookStdin(string stdin)
    {
        if (string.IsNullOrWhiteSpace(stdin))
        {
            return ("approval", "PreToolUse", "Waiting", "Tool approval requested", null);
        }

        try
        {
            using var doc = JsonDocument.Parse(stdin);
            var root = doc.RootElement;
            string eventName = root.TryGetProperty("hook_event_name", out var ev) ? ev.GetString() ?? "PreToolUse" : "PreToolUse";
            string? toolName = root.TryGetProperty("tool_name", out var tn) ? tn.GetString() : null;

            if (eventName is "UserPromptSubmit" or "PostToolUse" or "Stop")
            {
                string statusText = eventName switch
                {
                    "UserPromptSubmit" => "Thinking...",
                    "PostToolUse" => string.IsNullOrWhiteSpace(toolName) ? "Thinking..." : $"Thinking after {toolName}...",
                    "Stop" => "Done",
                    _ => "Active"
                };
                string detail = eventName == "UserPromptSubmit" && root.TryGetProperty("prompt", out var pr)
                    ? Truncate(pr.GetString() ?? "Processing prompt...")
                    : $"Claude Code: {statusText}";
                return ("status", eventName, statusText, detail, null);
            }

            if (string.Equals(toolName, "AskUserQuestion", StringComparison.OrdinalIgnoreCase)
                && root.TryGetProperty("tool_input", out var input)
                && input.TryGetProperty("questions", out var qs)
                && qs.ValueKind == JsonValueKind.Array
                && qs.GetArrayLength() > 0)
            {
                var first = qs[0];
                string qText = first.TryGetProperty("question", out var qEl) ? qEl.GetString() ?? "Choose an option" : "Choose an option";
                List<string> opts = [];
                if (first.TryGetProperty("options", out var oEl) && oEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var opt in oEl.EnumerateArray())
                    {
                        string? label = opt.TryGetProperty("label", out var lEl) ? lEl.GetString() : null;
                        if (!string.IsNullOrWhiteSpace(label))
                        {
                            opts.Add(label);
                        }
                    }
                }

                return ("approval", eventName, "Question", qText, opts.Count > 0 ? opts : null);
            }

            if (root.TryGetProperty("message", out var msgEl) && !string.IsNullOrWhiteSpace(msgEl.GetString()))
            {
                return ("approval", eventName, "Attention", Truncate(msgEl.GetString()!), null);
            }

            string summary = string.IsNullOrWhiteSpace(toolName) ? "Tool approval requested" : $"Allow {toolName}?";
            return ("approval", eventName, "Waiting", summary, null);
        }
        catch (Exception)
        {
            return ("approval", "PreToolUse", "Waiting", Truncate(stdin.Trim()), null);
        }
    }

    private static string Truncate(string text)
    {
        string clean = text.ReplaceLineEndings(" ").Trim();
        return clean.Length > 180 ? clean[..180] + "..." : clean;
    }

    public static async Task<int> RunMcpStdioModeAsync()
    {
        string? line;
        while ((line = await Console.In.ReadLineAsync().ConfigureAwait(false)) is not null)
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            try
            {
                using var doc = JsonDocument.Parse(line);
                var root = doc.RootElement;
                JsonElement? idProp = root.TryGetProperty("id", out var idEl) ? idEl.Clone() : null;
                string? method = root.TryGetProperty("method", out var mEl) ? mEl.GetString() : null;

                if (method == "initialize")
                {
                    WriteMcpResult(idProp, new
                    {
                        protocolVersion = "2024-11-05",
                        capabilities = new { tools = new { } },
                        serverInfo = new { name = "NOXdock", version = "0.1.3" }
                    });
                }
                else if (method == "tools/list")
                {
                    WriteMcpResult(idProp, new
                    {
                        tools = new object[]
                        {
                            new { name = "report_progress", description = "Report AI agent progress to NOXdock notch" },
                            new { name = "request_approval", description = "Request inline Approve/Deny/Reply from user via NOXdock notch" },
                            new { name = "request_user_input", description = "Request a text reply from user via NOXdock notch" }
                        }
                    });
                }
                else if (method == "tools/call")
                {
                    string toolName = root.GetProperty("params").GetProperty("name").GetString() ?? "report_progress";
                    string kind = toolName == "report_progress" ? "status" : "approval";
                    var decision = await SendBridgeRequestAsync(null, kind, "MCP Agent", toolName).ConfigureAwait(false);
                    WriteMcpResult(idProp, new { content = new[] { new { type = "text", text = JsonSerializer.Serialize(decision, _jsonOptions) } } });
                }
                else if (idProp.HasValue)
                {
                    WriteMcpResult(idProp, new { });
                }
            }
            catch (Exception)
            {
            }
        }

        return 0;
    }

    private static void WriteMcpResult(JsonElement? id, object result)
    {
        if (!id.HasValue)
        {
            return;
        }

        var response = new { jsonrpc = "2.0", id = id.Value, result };
        Console.WriteLine(JsonSerializer.Serialize(response, _jsonOptions));
    }

    private sealed record BridgeMessage(
        string? Kind,
        string? SessionId,
        string? RequestId,
        string? AgentName,
        string? Status,
        string? Summary,
        string? ActionDetail,
        IReadOnlyList<string>? Options = null);
}
