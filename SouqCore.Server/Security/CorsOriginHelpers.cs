namespace SouqCore.Server.Security;

public static class CorsOriginHelpers
{
    private static readonly string[] DefaultOrigins =
    [
        "https://localhost:4200",
        "http://localhost:4200",
        "http://127.0.0.1:4300",
        "http://localhost:4300"
    ];

    public static string[] ResolveAllowedOrigins(IConfiguration configuration)
    {
        var configured = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        var scalar = configuration["Cors:AllowedOrigins"];

        var combined = new List<string>(DefaultOrigins.Length + configured.Length + 2);
        combined.AddRange(configured);

        if (!string.IsNullOrWhiteSpace(scalar))
        {
            combined.AddRange(scalar.Split([',', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        var normalized = combined
            .Where(o => !string.IsNullOrWhiteSpace(o))
            .Select(o => o.Trim().TrimEnd('/'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return normalized.Length > 0 ? normalized : DefaultOrigins;
    }
}
