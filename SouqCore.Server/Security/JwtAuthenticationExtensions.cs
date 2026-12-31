using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Enums;
using SouqCore.Server.Realtime;

namespace SouqCore.Server.Security;

internal static class SecurityPolicyNames
{
    public const string CustomerOnly = nameof(CustomerOnly);
    public const string VendorOnly = nameof(VendorOnly);
    public const string AdminOnly = nameof(AdminOnly);
}

internal static class JwtAuthenticationExtensions
{
    public static IServiceCollection AddSouqCoreAuthentication(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer();

        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfiguration>((options, config) =>
            {
                var signingKey = config["Jwt:SigningKey"]
                    ?? "SouqCore_Dev_Signing_Key_Change_In_Production_32Chars!";
                if (signingKey.Length < 32)
                {
                    throw new InvalidOperationException("Jwt:SigningKey must be at least 32 characters.");
                }

                var issuer = config["Jwt:Issuer"] ?? "SouqCore";
                var audience = config["Jwt:Audience"] ?? "SouqCoreClients";

                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = issuer,
                    ValidateAudience = true,
                    ValidAudience = audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey)),
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromSeconds(15)
                };

                options.Events = new JwtBearerEvents
                {
                    OnMessageReceived = context =>
                    {
                        var accessToken = context.Request.Query["access_token"];
                        var path = context.HttpContext.Request.Path;
                        if (!string.IsNullOrEmpty(accessToken) &&
                            path.StartsWithSegments(SouqCoreHub.HubPath, StringComparison.OrdinalIgnoreCase))
                        {
                            context.Token = accessToken;
                        }
                        return Task.CompletedTask;
                    },
                    OnTokenValidated = async context =>
                    {
                        var rawId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier)
                            ?? context.Principal?.FindFirstValue("sub");
                        if (!Guid.TryParse(rawId, out var userId))
                        {
                            context.Fail("Invalid user identifier claim.");
                            return;
                        }

                        var users = context.HttpContext.RequestServices.GetService<IUserRepository>();
                        if (users is not null)
                        {
                            var dbUser = await users.GetByIdAsync(userId, context.HttpContext.RequestAborted);
                            if (dbUser is null || !dbUser.IsActive)
                            {
                                context.Fail("Account is inactive.");
                            }
                        }
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(SecurityPolicyNames.CustomerOnly, policy => policy.RequireRole(nameof(UserRole.Customer)))
            .AddPolicy(SecurityPolicyNames.VendorOnly, policy => policy.RequireRole(nameof(UserRole.Vendor)))
            .AddPolicy(SecurityPolicyNames.AdminOnly, policy => policy.RequireRole(nameof(UserRole.Admin)));

        return services;
    }
}
