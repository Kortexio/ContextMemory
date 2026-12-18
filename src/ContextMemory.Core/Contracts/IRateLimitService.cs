using ContextMemory.Core.Models;

namespace ContextMemory.Core.Contracts;

/// <summary>
/// Enforces per-app and per-user request/token rate limits.
/// </summary>
public interface IRateLimitService
{
    Task<RateLimitAcquireResult> TryAcquireAsync(
        string appId,
        string userId,
        int estimatedTokens,
        RateLimitConfig config,
        CancellationToken cancellationToken = default);

    Task ChargeAdditionalAsync(
        string appId,
        int additionalTokens,
        int additionalRequests = 0,
        CancellationToken cancellationToken = default);
}

public sealed class RateLimitAcquireResult
{
    public bool IsAcquired { get; init; }
    public int RetryAfterSeconds { get; init; }

    public static RateLimitAcquireResult Success() => new() { IsAcquired = true };
    public static RateLimitAcquireResult Rejected(int retryAfterSeconds) =>
        new() { IsAcquired = false, RetryAfterSeconds = retryAfterSeconds };
}
