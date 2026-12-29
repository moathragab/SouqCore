namespace SouqCore.Domain;

/// <summary>
/// Marker interface for SouqCore domain events raised by aggregates.
/// </summary>
public interface IDomainEvent
{
    DateTimeOffset OccurredAtUtc { get; }
}
