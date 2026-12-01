namespace NOXdock.Core.Developers;

/// <summary>
/// Represents a live coding-agent session (Antigravity, Claude Code, Codex CLI, MCP).
/// </summary>
public sealed record DeveloperAgentSession(
    string SessionId,
    string AgentName,
    string Status,
    string CurrentTask,
    DateTimeOffset UpdatedAt,
    string? ThinkingDetail = null,
    int? OutputTokens = null);

/// <summary>
/// Represents an inline human-in-the-loop approval or question/options request from an AI agent.
/// </summary>
public sealed record DeveloperApprovalRequest(
    string RequestId,
    string AgentName,
    string Summary,
    string ActionDetail,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string>? Options = null);

/// <summary>
/// Represents the user's decision returned to the waiting hook/MCP client.
/// </summary>
public sealed record DeveloperApprovalDecision(
    string RequestId,
    string Decision,
    string? ReplyText = null);
