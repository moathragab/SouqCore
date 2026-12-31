using System.Net;
using Microsoft.Extensions.Configuration;
using Npgsql;
using StackExchange.Redis;

namespace SouqCore.Infrastructure.Persistence;

/// <summary>
/// Normalizes PostgreSQL and Redis connection strings from ADO.NET or cloud URI formats (Supabase/Upstash/Railway).
/// </summary>
public static class ConnectionStringHelpers
{
    public static string ResolvePostgresConnectionString(IConfiguration configuration)
    {
        var raw = FirstNonEmpty(
            configuration.GetConnectionString("DefaultConnection"),
            configuration["DATABASE_URL"],
            "Host=localhost;Port=5434;Database=souqcore;Username=souqcore;Password=souqcore_dev_password_change_me");

        if (!raw.StartsWith("postgres://", StringComparison.OrdinalIgnoreCase) &&
            !raw.StartsWith("postgresql://", StringComparison.OrdinalIgnoreCase))
        {
            var builder = new NpgsqlConnectionStringBuilder(raw);
            if (builder.MaxPoolSize <= 0 || builder.MaxPoolSize > 25) builder.MaxPoolSize = 20;
            if (builder.Timeout <= 0 || builder.Timeout > 10) builder.Timeout = 5;
            if (builder.KeepAlive <= 0) builder.KeepAlive = 30;
            if (builder.ConnectionIdleLifetime <= 0) builder.ConnectionIdleLifetime = 60;
            return builder.ConnectionString;
        }

        return ParsePostgresUri(raw).ConnectionString;
    }

    public static string CreateHangfirePostgresConnectionString(string baseConnectionString, int maxPoolSize = 5)
    {
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            MaxPoolSize = Math.Clamp(maxPoolSize, 2, 10),
            MinPoolSize = 0
        };
        return builder.ConnectionString;
    }

    public static ConfigurationOptions? ResolveRedisOptions(IConfiguration configuration)
    {
        var raw = FirstNonEmpty(configuration.GetConnectionString("Redis"), configuration["REDIS_URL"]);
        if (string.IsNullOrWhiteSpace(raw)) return null;

        ConfigurationOptions options;
        if (raw.StartsWith("redis://", StringComparison.OrdinalIgnoreCase) ||
            raw.StartsWith("rediss://", StringComparison.OrdinalIgnoreCase))
        {
            var uri = new Uri(raw);
            var port = uri.Port > 0 ? uri.Port : 6379;
            options = new ConfigurationOptions
            {
                EndPoints = { { uri.Host, port } },
                Ssl = uri.Scheme.Equals("rediss", StringComparison.OrdinalIgnoreCase)
            };

            if (!string.IsNullOrEmpty(uri.UserInfo))
            {
                var parts = uri.UserInfo.Split(':', 2);
                if (parts.Length == 2)
                {
                    var user = Uri.UnescapeDataString(parts[0]);
                    if (!string.IsNullOrEmpty(user) && !string.Equals(user, "default", StringComparison.OrdinalIgnoreCase))
                    {
                        options.User = user;
                    }
                    options.Password = Uri.UnescapeDataString(parts[1]);
                }
                else if (parts.Length == 1 && !string.IsNullOrEmpty(parts[0]))
                {
                    options.Password = Uri.UnescapeDataString(parts[0]);
                }
            }
        }
        else
        {
            options = ConfigurationOptions.Parse(raw);
        }

        options.AbortOnConnectFail = false;
        if (options.ConnectTimeout <= 0 || options.ConnectTimeout > 5000) options.ConnectTimeout = 3000;
        if (options.SyncTimeout <= 0 || options.SyncTimeout > 5000) options.SyncTimeout = 3000;

        for (var i = 0; i < options.EndPoints.Count; i++)
        {
            if (options.EndPoints[i] is DnsEndPoint dns &&
                string.Equals(dns.Host, "localhost", StringComparison.OrdinalIgnoreCase))
            {
                options.EndPoints[i] = new IPEndPoint(IPAddress.Loopback, dns.Port);
            }
        }

        return options;
    }

    private static string FirstNonEmpty(params string?[] candidates)
    {
        foreach (var candidate in candidates)
        {
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                return candidate.Trim();
            }
        }

        return string.Empty;
    }

    private static NpgsqlConnectionStringBuilder ParsePostgresUri(string uriString)
    {
        var uri = new Uri(uriString);
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = uri.Host,
            Port = uri.Port > 0 ? uri.Port : 5432,
            Database = uri.AbsolutePath.TrimStart('/'),
            SslMode = SslMode.Require,
            MaxPoolSize = 20,
            Timeout = 5,
            KeepAlive = 30,
            ConnectionIdleLifetime = 60
        };

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            var parts = uri.UserInfo.Split(':', 2);
            builder.Username = Uri.UnescapeDataString(parts[0]);
            if (parts.Length > 1)
            {
                builder.Password = Uri.UnescapeDataString(parts[1]);
            }
        }

        if (!string.IsNullOrEmpty(uri.Query))
        {
            var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
            foreach (var pair in query)
            {
                var kv = pair.Split('=', 2);
                if (kv.Length != 2) continue;
                var key = Uri.UnescapeDataString(kv[0]).ToLowerInvariant();
                var val = Uri.UnescapeDataString(kv[1]);
                if (key == "sslmode" && Enum.TryParse<SslMode>(val.Replace("-", ""), ignoreCase: true, out var ssl))
                {
                    builder.SslMode = ssl;
                }
                else if (key == "channel_binding" && Enum.TryParse<ChannelBinding>(val, ignoreCase: true, out var cb))
                {
                    builder.ChannelBinding = cb;
                }
            }
        }

        return builder;
    }
}
