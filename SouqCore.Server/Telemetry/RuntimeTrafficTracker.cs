using System.Collections.Concurrent;

namespace SouqCore.Server.Telemetry;

public sealed record ApiTrafficEntry(
    DateTimeOffset TimestampUtc,
    string Method,
    string Path,
    int StatusCode,
    double ElapsedMs,
    string Role);

public sealed record TrafficTelemetrySnapshot(
    long TotalRequests,
    long Success2xx,
    long ClientError4xx,
    long ServerError5xx,
    double AverageLatencyMs,
    IReadOnlyList<ApiTrafficEntry> RecentRequests);

/// <summary>
/// Lightweight, thread-safe in-memory tracker recording live API throughput and latency for the Control Plane.
/// </summary>
public sealed class RuntimeTrafficTracker
{
    private const int MaxEntries = 45;
    private readonly ConcurrentQueue<ApiTrafficEntry> _recent = new();
    private long _totalRequests;
    private long _success2xx;
    private long _clientError4xx;
    private long _serverError5xx;
    private long _totalMicroseconds;

    public DateTimeOffset StartedAtUtc { get; } = DateTimeOffset.UtcNow;

    public void Record(string method, string path, int statusCode, double elapsedMs, string? role)
    {
        Interlocked.Increment(ref _totalRequests);
        Interlocked.Add(ref _totalMicroseconds, (long)(elapsedMs * 1000d));

        if (statusCode is >= 200 and < 300) Interlocked.Increment(ref _success2xx);
        else if (statusCode is >= 400 and < 500) Interlocked.Increment(ref _clientError4xx);
        else if (statusCode >= 500) Interlocked.Increment(ref _serverError5xx);

        _recent.Enqueue(new ApiTrafficEntry(
            DateTimeOffset.UtcNow,
            method,
            path,
            statusCode,
            Math.Round(elapsedMs, 1),
            string.IsNullOrWhiteSpace(role) ? "Anonymous" : role));

        while (_recent.Count > MaxEntries && _recent.TryDequeue(out _)) { }
    }

    public TrafficTelemetrySnapshot GetSnapshot()
    {
        var total = Interlocked.Read(ref _totalRequests);
        var avgMs = total == 0 ? 0d : Math.Round((Interlocked.Read(ref _totalMicroseconds) / 1000d) / total, 1);

        return new TrafficTelemetrySnapshot(
            total,
            Interlocked.Read(ref _success2xx),
            Interlocked.Read(ref _clientError4xx),
            Interlocked.Read(ref _serverError5xx),
            avgMs,
            _recent.Reverse().ToList());
    }
}
