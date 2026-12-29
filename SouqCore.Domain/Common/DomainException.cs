namespace SouqCore.Domain.Common;

/// <summary>
/// Base exception for all domain rule and invariant violations.
/// </summary>
public abstract class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Raised when a business rule or domain invariant is violated.
/// </summary>
public sealed class DomainRuleViolationException(string code, string message)
    : DomainException(code, message);

/// <summary>
/// Raised when an entity attempts an invalid state machine transition.
/// </summary>
public sealed class InvalidStateTransitionException(string code, string message)
    : DomainException(code, message);

/// <summary>
/// Raised when requested reservation quantity exceeds available inventory.
/// </summary>
public sealed class InsufficientStockException(Guid productId, int requested, int available)
    : DomainException(
        "STOCK_INSUFFICIENT",
        $"Insufficient stock for product '{productId}': requested {requested}, available {available}.")
{
    public Guid ProductId { get; } = productId;
    public int Requested { get; } = requested;
    public int Available { get; } = available;
}
