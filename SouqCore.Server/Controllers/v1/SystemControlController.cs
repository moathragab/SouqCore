using System.Diagnostics;
using System.Runtime.InteropServices;
using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Abstractions;
using SouqCore.Application.Features.Admin;
using SouqCore.Application.Features.Orders;
using SouqCore.Infrastructure.BackgroundJobs;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Server.Realtime;
using SouqCore.Server.Security;
using SouqCore.Server.Telemetry;

namespace SouqCore.Server.Controllers.v1;

[ApiController]
[ApiVersion("1.0")]
[Route("api/v{version:apiVersion}/control-plane")]
[Authorize(Policy = SecurityPolicyNames.AdminOnly)]
[Produces("application/json")]
public sealed class SystemControlController(
    IDispatcher dispatcher,
    IInfrastructureHealthReader healthReader,
    RuntimeTrafficTracker trafficTracker,
    IPaymobGateway paymobGateway,
    IDemoAuthOptions demoOptions,
    IConfiguration configuration,
    IWebHostEnvironment hostEnv,
    OutboxProcessorJob outboxProcessorJob) : ControllerBase
{
    public sealed record ServerRuntimeSnapshot(
        string EnvironmentName,
        string DotNetVersion,
        string OsDescription,
        int ProcessId,
        double WorkingSetMb,
        double GcMemoryMb,
        int ThreadCount,
        long UptimeSeconds,
        DateTimeOffset ServerUtc);

    public sealed record IntegrationsReadinessSnapshot(
        bool PaymobConfigured,
        bool GoogleOAuthConfigured,
        bool StripeLiveConfigured,
        bool CloudinaryConfigured,
        bool DemoAuthEnabled,
        bool HangfireEnabled,
        int AuthRateLimitPerMin,
        int CheckoutRateLimitPerMin);

    public sealed record RealtimeSnapshot(
        int ConnectedCount,
        IReadOnlyList<HubConnectionSnapshot> Clients);

    public sealed record ControlPlaneSnapshotDto(
        ServerRuntimeSnapshot Server,
        DatabaseDiagnosticsSnapshot Database,
        RedisProbeResult Cache,
        TrafficTelemetrySnapshot Traffic,
        RealtimeSnapshot Realtime,
        PlatformSettingsDto Switches,
        IntegrationsReadinessSnapshot Integrations,
        IReadOnlyList<WebhookLogDto> RecentWebhooks,
        IReadOnlyList<OutboxStatusDto> RecentOutbox);

    public sealed record BroadcastRequest(
        string TitleEn,
        string TitleAr,
        string MessageEn,
        string MessageAr,
        string TargetScope = "All");

    public sealed record BroadcastResponse(int DeliveredCount);
    public sealed record JobTriggerResponse(string JobName, string Outcome, DateTimeOffset ExecutedAtUtc);

    [HttpGet("snapshot")]
    [ProducesResponseType<ControlPlaneSnapshotDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<ControlPlaneSnapshotDto>> GetSnapshot(CancellationToken ct)
    {
        using var proc = Process.GetCurrentProcess();
        var serverInfo = new ServerRuntimeSnapshot(
            hostEnv.EnvironmentName,
            RuntimeInformation.FrameworkDescription,
            RuntimeInformation.OSDescription,
            proc.Id,
            Math.Round(proc.WorkingSet64 / (1024.0 * 1024.0), 1),
            Math.Round(GC.GetTotalMemory(false) / (1024.0 * 1024.0), 1),
            proc.Threads.Count,
            Math.Max(0, (long)(DateTimeOffset.UtcNow - trafficTracker.StartedAtUtc).TotalSeconds),
            DateTimeOffset.UtcNow);

        var dbDiag = await healthReader.GetDatabaseDiagnosticsAsync(ct);
        var redisProbe = await healthReader.ProbeRedisAsync(testWrite: false, ct);
        var adminDash = await dispatcher.SendQueryAsync(new GetAdminDashboardQuery(), ct);
        var settings = await dispatcher.SendQueryAsync(new GetPlatformSettingsQuery(), ct);
        var hubClients = SouqCoreHub.GetActiveConnections();

        var stripeSecret = configuration["Stripe:SecretKey"] ?? string.Empty;
        var stripeLive = !string.IsNullOrWhiteSpace(stripeSecret) &&
                         !stripeSecret.Contains("replace_me", StringComparison.OrdinalIgnoreCase) &&
                         (stripeSecret.StartsWith("sk_test_", StringComparison.Ordinal) || stripeSecret.StartsWith("sk_live_", StringComparison.Ordinal));

        var integrations = new IntegrationsReadinessSnapshot(
            paymobGateway.IsConfigured,
            !string.IsNullOrWhiteSpace(configuration["Google:ClientId"]),
            stripeLive,
            !string.IsNullOrWhiteSpace(configuration["Cloudinary:Url"]),
            demoOptions.Enabled,
            !string.Equals(configuration["Hangfire:Enabled"], "false", StringComparison.OrdinalIgnoreCase),
            configuration.GetValue("RateLimiting:AuthPermitPerMinute", 40),
            configuration.GetValue("RateLimiting:CheckoutPermitPerMinute", 30));

        return Ok(new ControlPlaneSnapshotDto(
            serverInfo,
            dbDiag,
            redisProbe,
            trafficTracker.GetSnapshot(),
            new RealtimeSnapshot(hubClients.Count, hubClients),
            settings,
            integrations,
            adminDash.RecentWebhooks,
            adminDash.RecentOutboxMessages));
    }

    [HttpPut("switches")]
    [ProducesResponseType<PlatformSettingsDto>(StatusCodes.Status200OK)]
    public async Task<ActionResult<PlatformSettingsDto>> UpdateSwitches(
        [FromBody] UpdatePlatformSettingsCommand command,
        CancellationToken ct) =>
        Ok(await dispatcher.SendCommandAsync(command, ct));

    [HttpPost("cache/probe")]
    [ProducesResponseType<RedisProbeResult>(StatusCodes.Status200OK)]
    public async Task<ActionResult<RedisProbeResult>> ProbeCache(CancellationToken ct) =>
        Ok(await healthReader.ProbeRedisAsync(testWrite: true, ct));

    [HttpPost("jobs/release-reservations")]
    [ProducesResponseType<JobTriggerResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<JobTriggerResponse>> RunReservationExpiry(CancellationToken ct)
    {
        var count = await dispatcher.SendCommandAsync(new ReleaseExpiredReservationsCommand(), ct);
        return Ok(new JobTriggerResponse("ReleaseExpiredReservations", $"Released {count} expired hold(s).", DateTimeOffset.UtcNow));
    }

    [HttpPost("jobs/process-outbox")]
    [ProducesResponseType<JobTriggerResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<JobTriggerResponse>> RunOutboxProcessor(CancellationToken ct)
    {
        await outboxProcessorJob.ExecuteAsync(ct);
        return Ok(new JobTriggerResponse("OutboxProcessorJob", "Pending outbox queue processed.", DateTimeOffset.UtcNow));
    }

    [HttpPost("broadcast")]
    [ProducesResponseType<BroadcastResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<BroadcastResponse>> Broadcast(
        [FromBody] BroadcastRequest request,
        CancellationToken ct)
    {
        var count = await dispatcher.SendCommandAsync(
            new BroadcastSystemNotificationCommand(
                request.TitleEn,
                request.TitleAr,
                request.MessageEn,
                request.MessageAr,
                request.TargetScope),
            ct);
        return Ok(new BroadcastResponse(count));
    }
}
