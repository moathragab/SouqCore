using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Orders;
using SouqCore.Infrastructure.Persistence;

namespace SouqCore.Infrastructure.BackgroundJobs;

/// <summary>
/// Periodic Hangfire job releasing expired 15-minute checkout stock holds back to available inventory.
/// </summary>
public sealed class ReservationExpiryJob(
    IServiceScopeFactory scopeFactory,
    ILogger<ReservationExpiryJob> logger)
{
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<ICommandHandler<ReleaseExpiredReservationsCommand, int>>();
        var released = await handler.HandleAsync(new ReleaseExpiredReservationsCommand(), ct);
        if (released > 0)
        {
            logger.LogInformation("Released {Count} expired inventory reservation(s).", released);
        }
    }
}

/// <summary>
/// Processes pending transactional outbox messages reliably after database commits.
/// </summary>
public sealed class OutboxProcessorJob(
    IServiceScopeFactory scopeFactory,
    ILogger<OutboxProcessorJob> logger)
{
    public async Task ExecuteAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
        var clock = scope.ServiceProvider.GetRequiredService<IClock>();

        var pending = await db.OutboxMessages
            .Where(m => m.ProcessedAtUtc == null && m.RetryCount < 5)
            .OrderBy(m => m.OccurredAtUtc)
            .Take(50)
            .ToListAsync(ct);

        if (pending.Count == 0) return;

        var now = clock.UtcNow;
        foreach (var msg in pending)
        {
            try
            {
                msg.MarkProcessed(now);
            }
            catch (Exception ex)
            {
                msg.RecordFailure(ex.Message);
                logger.LogWarning(ex, "Failed processing outbox message {OutboxId}", msg.Id);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
