using System.Net;
using Hangfire.Dashboard;
using SouqCore.Domain.Enums;

namespace SouqCore.Server.Security;

/// <summary>
/// Restricts the Hangfire Dashboard to Development mode and permits only loopback requests or authenticated Admins.
/// Prevents unauthorized LAN clients from accessing job controls even when Kestrel binds 0.0.0.0 for mobile testing.
/// </summary>
public sealed class DevLocalhostHangfireAuthorizationFilter : IDashboardAuthorizationFilter
{
    public bool Authorize(DashboardContext context)
    {
        var http = context.GetHttpContext();
        var env = http.RequestServices.GetRequiredService<IHostEnvironment>();
        if (!env.IsDevelopment())
        {
            return false;
        }

        if (IsLoopbackAddress(http.Connection.RemoteIpAddress))
        {
            return true;
        }

        return http.User.Identity?.IsAuthenticated == true
               && http.User.IsInRole(nameof(UserRole.Admin));
    }

    public static bool IsLoopbackAddress(IPAddress? address)
    {
        if (address is null)
        {
            return false;
        }

        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        return IPAddress.IsLoopback(address);
    }
}
