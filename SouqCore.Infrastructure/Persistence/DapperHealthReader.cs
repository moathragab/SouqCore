using System.Diagnostics;
using Dapper;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StackExchange.Redis;

namespace SouqCore.Infrastructure.Persistence;

public sealed record InfrastructureHealthReport(
    string Status,
    string Database,
    string Redis,
    int ApprovedVendors,
    int ActiveProducts,
    int TotalOrders);

public sealed record TableCountDto(string TableName, int RowCount);

public sealed record RedisProbeResult(
    string Status,
    double LatencyMs,
    bool ReadWriteVerified,
    string LockMode,
    string? Details);

public sealed record DatabaseDiagnosticsSnapshot(
    string Status,
    double PingLatencyMs,
    string PostgresVersion,
    int ActiveReservationsCount,
    int PendingOutboxCount,
    decimal LedgerNetSum,
    IReadOnlyList<TableCountDto> Tables);

/// <summary>
/// High-speed read-only telemetry and diagnostics powered by Dapper + PostgreSQL + Redis.
/// </summary>
public interface IInfrastructureHealthReader
{
    Task<InfrastructureHealthReport> CheckHealthAsync(CancellationToken ct = default);
    Task<DatabaseDiagnosticsSnapshot> GetDatabaseDiagnosticsAsync(CancellationToken ct = default);
    Task<RedisProbeResult> ProbeRedisAsync(bool testWrite = false, CancellationToken ct = default);
}

internal sealed class DapperHealthReader(
    IConfiguration configuration,
    IConnectionMultiplexer? redis = null) : IInfrastructureHealthReader
{
    public async Task<InfrastructureHealthReport> CheckHealthAsync(CancellationToken ct = default)
    {
        var dbStatus = "Unhealthy";
        var approvedVendors = 0;
        var activeProducts = 0;
        var totalOrders = 0;

        try
        {
            var connStr = ConnectionStringHelpers.ResolvePostgresConnectionString(configuration);
            await using var conn = new NpgsqlConnection(connStr);
            await conn.OpenAsync(ct);

            var row = await conn.QuerySingleAsync<(int Vendors, int Products, int Orders)>(
                new CommandDefinition(
                    """
                    SELECT
                        (SELECT COUNT(*)::int FROM vendor_stores WHERE "Status" = 'Approved'),
                        (SELECT COUNT(*)::int FROM products WHERE "IsActive" = TRUE),
                        (SELECT COUNT(*)::int FROM master_orders);
                    """,
                    cancellationToken: ct));

            approvedVendors = row.Vendors;
            activeProducts = row.Products;
            totalOrders = row.Orders;
            dbStatus = "Healthy";
        }
        catch
        {
            dbStatus = "Unhealthy";
        }

        var redisStatus = "Disabled";
        if (redis is not null)
        {
            try
            {
                if (redis.IsConnected)
                {
                    await redis.GetDatabase().PingAsync();
                    redisStatus = "Healthy";
                }
                else
                {
                    redisStatus = "Disconnected";
                }
            }
            catch
            {
                redisStatus = "Unhealthy";
            }
        }

        var overall = dbStatus == "Healthy" ? "Healthy" : "Degraded";
        return new InfrastructureHealthReport(overall, dbStatus, redisStatus, approvedVendors, activeProducts, totalOrders);
    }

    public async Task<DatabaseDiagnosticsSnapshot> GetDatabaseDiagnosticsAsync(CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var connStr = ConnectionStringHelpers.ResolvePostgresConnectionString(configuration);
            await using var conn = new NpgsqlConnection(connStr);
            await conn.OpenAsync(ct);

            var pgVersion = await conn.ExecuteScalarAsync<string>(new CommandDefinition("SELECT split_part(version(), ',', 1);", cancellationToken: ct)) ?? "PostgreSQL";
            var summary = await conn.QuerySingleAsync<(int ActiveRes, int PendingOutbox, decimal LedgerNet)>(
                new CommandDefinition(
                    """
                    SELECT
                        (SELECT COUNT(*)::int FROM inventory_reservations WHERE "Status" = 'Active'),
                        (SELECT COUNT(*)::int FROM outbox_messages WHERE "ProcessedAtUtc" IS NULL),
                        COALESCE((SELECT SUM("SignedAmount") FROM ledger_entries WHERE "EntryType" IN ('SaleCredit', 'PlatformFee', 'RefundReversal', 'PlatformFeeReversal')), 0);
                    """,
                    cancellationToken: ct));

            var counts = await conn.QueryAsync<TableCountDto>(
                new CommandDefinition(
                    """
                    SELECT table_name AS TableName, row_count AS RowCount FROM (
                        SELECT 'users' AS table_name, (SELECT COUNT(*)::int FROM users) AS row_count UNION ALL
                        SELECT 'vendor_stores', (SELECT COUNT(*)::int FROM vendor_stores) UNION ALL
                        SELECT 'products', (SELECT COUNT(*)::int FROM products) UNION ALL
                        SELECT 'inventory_items', (SELECT COUNT(*)::int FROM inventory_items) UNION ALL
                        SELECT 'inventory_reservations', (SELECT COUNT(*)::int FROM inventory_reservations) UNION ALL
                        SELECT 'carts', (SELECT COUNT(*)::int FROM carts) UNION ALL
                        SELECT 'master_orders', (SELECT COUNT(*)::int FROM master_orders) UNION ALL
                        SELECT 'vendor_orders', (SELECT COUNT(*)::int FROM vendor_orders) UNION ALL
                        SELECT 'ledger_entries', (SELECT COUNT(*)::int FROM ledger_entries) UNION ALL
                        SELECT 'user_notifications', (SELECT COUNT(*)::int FROM user_notifications) UNION ALL
                        SELECT 'coupons', (SELECT COUNT(*)::int FROM coupons) UNION ALL
                        SELECT 'product_reviews', (SELECT COUNT(*)::int FROM product_reviews) UNION ALL
                        SELECT 'customer_addresses', (SELECT COUNT(*)::int FROM customer_addresses) UNION ALL
                        SELECT 'wishlist_items', (SELECT COUNT(*)::int FROM wishlist_items) UNION ALL
                        SELECT 'webhook_events', (SELECT COUNT(*)::int FROM webhook_events) UNION ALL
                        SELECT 'outbox_messages', (SELECT COUNT(*)::int FROM outbox_messages)
                    ) t;
                    """,
                    cancellationToken: ct));

            sw.Stop();
            return new DatabaseDiagnosticsSnapshot(
                "Healthy",
                Math.Round(sw.Elapsed.TotalMilliseconds, 1),
                pgVersion,
                summary.ActiveRes,
                summary.PendingOutbox,
                summary.LedgerNet,
                counts.ToList());
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new DatabaseDiagnosticsSnapshot("Unhealthy", Math.Round(sw.Elapsed.TotalMilliseconds, 1), ex.Message, 0, 0, 0m, []);
        }
    }

    public async Task<RedisProbeResult> ProbeRedisAsync(bool testWrite = false, CancellationToken ct = default)
    {
        if (redis is null)
        {
            return new RedisProbeResult("Disabled", 0, false, "In-Memory Semaphore", "Redis multiplexer is not configured; local fallback active.");
        }

        if (!redis.IsConnected)
        {
            return new RedisProbeResult("Disconnected", 0, false, "In-Memory Fallback", "Redis server unreachable.");
        }

        var sw = Stopwatch.StartNew();
        try
        {
            var db = redis.GetDatabase();
            var ping = await db.PingAsync();
            var verified = false;
            if (testWrite)
            {
                var probeKey = $"souqcore:control:probe:{Guid.NewGuid():N}";
                await db.StringSetAsync(probeKey, "ok", TimeSpan.FromSeconds(10));
                var readBack = await db.StringGetAsync(probeKey);
                await db.KeyDeleteAsync(probeKey);
                verified = readBack == "ok";
            }

            sw.Stop();
            return new RedisProbeResult(
                "Healthy",
                Math.Round(Math.Max(ping.TotalMilliseconds, sw.Elapsed.TotalMilliseconds), 2),
                verified,
                "Redis Distributed SET NX PX + Lua",
                $"Connected to {redis.GetEndPoints().FirstOrDefault()}");
        }
        catch (Exception ex)
        {
            sw.Stop();
            return new RedisProbeResult("Unhealthy", Math.Round(sw.Elapsed.TotalMilliseconds, 2), false, "In-Memory Fallback", ex.Message);
        }
    }
}
