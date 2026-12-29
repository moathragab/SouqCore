using SouqCore.Domain.Common;

namespace SouqCore.Domain.Entities;

/// <summary>
/// Tracks processed external webhook event IDs (e.g., Stripe) to enforce strict idempotency.
/// </summary>
public sealed class WebhookEvent : Entity
{
    public string Provider { get; private set; } = string.Empty;
    public string EventId { get; private set; } = string.Empty;
    public string EventType { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; private set; }

    private WebhookEvent() { }

    public static WebhookEvent Create(
        string provider,
        string eventId,
        string eventType,
        string payloadJson,
        DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(provider) || string.IsNullOrWhiteSpace(eventId))
        {
            throw new DomainRuleViolationException("WEBHOOK_KEY_REQUIRED", "Provider and EventId are required.");
        }

        return new WebhookEvent
        {
            Id = Guid.NewGuid(),
            Provider = provider.Trim(),
            EventId = eventId.Trim(),
            EventType = eventType?.Trim() ?? string.Empty,
            PayloadJson = payloadJson ?? "{}",
            ProcessedAtUtc = utcNow
        };
    }
}

/// <summary>
/// Stores HTTP idempotency responses to guarantee safe retries on checkout and payment endpoints.
/// </summary>
public sealed class IdempotencyRecord : Entity
{
    public string Key { get; private set; } = string.Empty;
    public string RequestHash { get; private set; } = string.Empty;
    public int ResponseStatus { get; private set; }
    public string ResponseBodyJson { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; private set; }
    public DateTimeOffset ExpiresAtUtc { get; private set; }

    private IdempotencyRecord() { }

    public static IdempotencyRecord Create(
        string key,
        string requestHash,
        int responseStatus,
        string responseBodyJson,
        DateTimeOffset utcNow,
        TimeSpan? ttl = null)
    {
        if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(requestHash))
        {
            throw new DomainRuleViolationException("IDEMPOTENCY_INVALID", "Key and RequestHash are required.");
        }

        return new IdempotencyRecord
        {
            Id = Guid.NewGuid(),
            Key = key.Trim(),
            RequestHash = requestHash.Trim(),
            ResponseStatus = responseStatus,
            ResponseBodyJson = responseBodyJson ?? "{}",
            CreatedAtUtc = utcNow,
            ExpiresAtUtc = utcNow.Add(ttl ?? TimeSpan.FromHours(24))
        };
    }

    public void EnsureMatchesRequestHash(string incomingHash)
    {
        if (!string.Equals(RequestHash, incomingHash, StringComparison.Ordinal))
        {
            throw new DomainRuleViolationException(
                "IDEMPOTENCY_PAYLOAD_MISMATCH",
                $"Idempotency-Key '{Key}' was reused with a different request payload.");
        }
    }
}

/// <summary>
/// Transactional outbox message guaranteeing reliable SignalR / notification delivery after commit.
/// </summary>
public sealed class OutboxMessage : Entity
{
    public string EventType { get; private set; } = string.Empty;
    public string PayloadJson { get; private set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; private set; }
    public DateTimeOffset? ProcessedAtUtc { get; private set; }
    public int RetryCount { get; private set; }
    public string? LastError { get; private set; }

    private OutboxMessage() { }

    public static OutboxMessage Create(string eventType, string payloadJson, DateTimeOffset utcNow)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new DomainRuleViolationException("OUTBOX_TYPE_REQUIRED", "EventType is required.");
        }

        return new OutboxMessage
        {
            Id = Guid.NewGuid(),
            EventType = eventType.Trim(),
            PayloadJson = payloadJson ?? "{}",
            OccurredAtUtc = utcNow
        };
    }

    public void MarkProcessed(DateTimeOffset utcNow)
    {
        ProcessedAtUtc = utcNow;
        LastError = null;
    }

    public void RecordFailure(string error)
    {
        RetryCount++;
        LastError = error;
    }
}
