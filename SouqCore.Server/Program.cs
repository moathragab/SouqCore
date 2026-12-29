using System.Diagnostics;
using System.Security.Claims;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Asp.Versioning;
using Hangfire;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Serilog;
using SouqCore.Application;
using SouqCore.Application.Abstractions;
using SouqCore.Infrastructure;
using SouqCore.Infrastructure.BackgroundJobs;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Infrastructure.Seed;
using SouqCore.Server.Middleware;
using SouqCore.Server.Realtime;
using SouqCore.Server.Security;
using SouqCore.Server.Telemetry;

var builder = WebApplication.CreateBuilder(args);

builder.Host.UseSerilog((context, services, configuration) =>
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .WriteTo.Console());

builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<RuntimeTrafficTracker>();
builder.Services.AddScoped<ICurrentUserService, HttpContextCurrentUserService>();
builder.Services.AddScoped<IRealtimeNotifier, SignalRRealtimeNotifier>();

builder.Services.AddSouqCoreApplication();
builder.Services.AddSouqCoreInfrastructure(builder.Configuration);
builder.Services.AddSouqCoreAuthentication(builder.Configuration);

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddControllers()
    .AddJsonOptions(options =>
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services.AddSignalR()
    .AddJsonProtocol(options =>
        options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

builder.Services
    .AddApiVersioning(options =>
    {
        options.DefaultApiVersion = new ApiVersion(1, 0);
        options.AssumeDefaultVersionWhenUnspecified = true;
        options.ReportApiVersions = true;
    })
    .AddMvc()
    .AddApiExplorer(options =>
    {
        options.GroupNameFormat = "'v'VVV";
        options.SubstituteApiVersionInUrl = true;
    });

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? ["https://localhost:50155", "http://localhost:4200", "https://localhost:4200"];

builder.Services.AddCors(options =>
{
    options.AddPolicy("SouqCoreFrontend", policy =>
        policy
            .WithOrigins(allowedOrigins)
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials());
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, token) =>
    {
        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = "Rate limit exceeded. Please wait briefly before retrying.",
            Type = "https://souqcore.dev/errors/rate-limit-exceeded",
            Instance = context.HttpContext.Request.Path
        };
        problem.Extensions["code"] = "RATE_LIMIT_EXCEEDED";
        await context.HttpContext.Response.WriteAsJsonAsync(problem, token);
    };

    options.AddPolicy("auth", httpContext =>
    {
        var permit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:AuthPermitPerMinute", 40);
        return RateLimitPartition.GetFixedWindowLimiter(
            httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });

    options.AddPolicy("checkout", httpContext =>
    {
        var permit = httpContext.RequestServices.GetRequiredService<IConfiguration>()
            .GetValue("RateLimiting:CheckoutPermitPerMinute", 30);
        var key = httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier)
            ?? httpContext.User.Identity?.Name
            ?? httpContext.Connection.RemoteIpAddress?.ToString()
            ?? "anonymous";
        return RateLimitPartition.GetFixedWindowLimiter(
            key,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permit,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            });
    });
});

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

builder.Services.AddOpenApi();

var app = builder.Build();

// Guard against running in Production with the hardcoded local dev JWT signing key
if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing"))
{
    var jwtKey = app.Configuration["Jwt:SigningKey"];
    if (string.IsNullOrWhiteSpace(jwtKey) ||
        jwtKey.Contains("Change_In_Production", StringComparison.OrdinalIgnoreCase) ||
        jwtKey.Length < 32)
    {
        throw new InvalidOperationException(
            "Production startup blocked: Configure a strong Jwt:SigningKey (>= 32 chars) via environment variables or secrets.");
    }
}

// Apply EF Core migrations & idempotent demo seed on startup
await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SouqCoreDbContext>();
    await db.Database.MigrateAsync();
}
await SeedData.EnsureSeededAsync(app.Services);

if (!string.Equals(app.Configuration["Hangfire:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
{
    var recurringJobs = app.Services.GetRequiredService<IRecurringJobManager>();
    recurringJobs.AddOrUpdate<ReservationExpiryJob>(
        "release-expired-reservations",
        job => job.ExecuteAsync(CancellationToken.None),
        Cron.Minutely);

    recurringJobs.AddOrUpdate<OutboxProcessorJob>(
        "process-outbox-messages",
        job => job.ExecuteAsync(CancellationToken.None),
        Cron.Minutely);
}

app.UseForwardedHeaders();

// Record real final HTTP status codes (including exceptions converted by GlobalExceptionHandler)
app.Use(async (context, next) =>
{
    var path = context.Request.Path.Value ?? string.Empty;
    if (!path.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("/api/v1/control-plane/snapshot", StringComparison.OrdinalIgnoreCase))
    {
        await next();
        return;
    }

    var tracker = context.RequestServices.GetRequiredService<RuntimeTrafficTracker>();
    var sw = Stopwatch.StartNew();
    try
    {
        await next();
    }
    finally
    {
        sw.Stop();
        var role = context.User.FindFirstValue(ClaimTypes.Role);
        tracker.Record(context.Request.Method, path, context.Response.StatusCode, sw.Elapsed.TotalMilliseconds, role);
    }
});

app.UseExceptionHandler();
app.UseSerilogRequestLogging();

app.Use(async (context, next) =>
{
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

var uploadsRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot", "uploads");
Directory.CreateDirectory(uploadsRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads"
});

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapStaticAssets();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
else if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
}

if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHttpsRedirection();
}

app.UseCors("SouqCoreFrontend");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

app.MapGet("/api/health", async (IInfrastructureHealthReader healthReader, CancellationToken ct) =>
{
    var report = await healthReader.CheckHealthAsync(ct);
    var statusCode = report.Status == "Healthy" ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
    return Results.Json(report, statusCode: statusCode);
}).AllowAnonymous();

app.MapControllers();
app.MapHub<SouqCoreHub>(SouqCoreHub.HubPath);
app.MapFallbackToFile("/index.html");

app.Run();

public partial class Program;
