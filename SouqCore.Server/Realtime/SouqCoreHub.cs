using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SouqCore.Domain.Enums;
using SouqCore.Infrastructure.Security;

namespace SouqCore.Server.Realtime;

public sealed record HubConnectionSnapshot(
    string ConnectionId,
    string UserId,
    string Email,
    string Role,
    DateTimeOffset ConnectedAtUtc);

/// <summary>
/// Authenticated SignalR hub assigning connections exclusively to server-verified customer, vendor, or admin groups.
/// </summary>
[Authorize]
public sealed class SouqCoreHub : Hub
{
    private static readonly ConcurrentDictionary<string, HubConnectionSnapshot> ActiveConnections = new();

    public const string HubPath = "/hubs/souqcore";

    public static string UserGroup(Guid userId) => $"user:{userId}";
    public static string CustomerGroup(Guid customerId) => $"customer:{customerId}";
    public static string VendorGroup(Guid vendorStoreId) => $"vendor:{vendorStoreId}";
    public const string AdminGroup = "admin";

    public static IReadOnlyList<HubConnectionSnapshot> GetActiveConnections() =>
        ActiveConnections.Values.OrderByDescending(c => c.ConnectedAtUtc).ToList();

    public override async Task OnConnectedAsync()
    {
        var user = Context.User;
        if (user?.Identity?.IsAuthenticated == true)
        {
            var rawUserId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub") ?? string.Empty;
            var email = user.FindFirstValue(ClaimTypes.Email) ?? user.FindFirstValue("email") ?? "user";
            var rawRole = user.FindFirstValue(ClaimTypes.Role) ?? "Unknown";
            var rawStoreId = user.FindFirstValue(JwtTokenService.VendorStoreClaimType);

            ActiveConnections[Context.ConnectionId] = new HubConnectionSnapshot(
                Context.ConnectionId,
                rawUserId,
                email,
                rawRole,
                DateTimeOffset.UtcNow);

            if (Guid.TryParse(rawUserId, out var authenticatedUserId))
            {
                await Groups.AddToGroupAsync(Context.ConnectionId, UserGroup(authenticatedUserId));
            }

            if (Enum.TryParse<UserRole>(rawRole, ignoreCase: true, out var role))
            {
                if (role == UserRole.Customer && Guid.TryParse(rawUserId, out var customerId))
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, CustomerGroup(customerId));
                }
                else if (role == UserRole.Vendor && Guid.TryParse(rawStoreId, out var storeId))
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, VendorGroup(storeId));
                }
                else if (role == UserRole.Admin)
                {
                    await Groups.AddToGroupAsync(Context.ConnectionId, AdminGroup);
                }
            }
        }

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        ActiveConnections.TryRemove(Context.ConnectionId, out _);
        return base.OnDisconnectedAsync(exception);
    }
}
