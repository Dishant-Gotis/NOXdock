namespace NOXdock.Core.Developers;

/// <summary>
/// Coordinates two-way developer activity updates and inline Approve/Deny/Reply handshakes.
/// </summary>
public interface IDeveloperActivityProvider : IDisposable
{
    event Action<DeveloperAgentSession>? SessionUpdated;

    event Action<DeveloperApprovalRequest>? ApprovalRequested;

    IReadOnlyList<DeveloperAgentSession> ActiveSessions { get; }

    DeveloperApprovalRequest? PendingApproval { get; }

    Task StartAsync(CancellationToken cancellationToken = default);

    Task RespondToApprovalAsync(string requestId, string decision, string? replyText = null);
}
