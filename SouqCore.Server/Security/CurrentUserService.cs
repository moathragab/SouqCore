using System.Security.Claims;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Enums;
using SouqCore.Infrastructure.Security;

namespace SouqCore.Server.Security;

internal sealed class HttpContextCurrentUserService(IHttpContextAccessor httpContextAccessor) : ICurrentUserService
{
    private ClaimsPrincipal? User => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated => User?.Identity?.IsAuthenticated == true;

    public Guid? UserId
    {
        get
        {
            var raw = User?.FindFirstValue(ClaimTypes.NameIdentifier) ?? User?.FindFirstValue("sub");
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }

    public UserRole? Role
    {
        get
        {
            var raw = User?.FindFirstValue(ClaimTypes.Role);
            return Enum.TryParse<UserRole>(raw, ignoreCase: true, out var role) ? role : null;
        }
    }

    public Guid? VendorStoreId
    {
        get
        {
            var raw = User?.FindFirstValue(JwtTokenService.VendorStoreClaimType);
            return Guid.TryParse(raw, out var id) ? id : null;
        }
    }
}
