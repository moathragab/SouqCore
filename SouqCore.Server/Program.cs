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
using Microsoft.OpenApi;
using Scalar.AspNetCore;
using Serilog;
using SouqCore.Application;
using SouqCore.Application.Abstractions;
using SouqCore.Domain.Enums;
using SouqCore.Infrastructure;
using SouqCore.Infrastructure.BackgroundJobs;
using SouqCore.Infrastructure.Persistence;
using SouqCore.Infrastructure.Seed;
using SouqCore.Server.Middleware;
using SouqCore.Server.Realtime;
using SouqCore.Server.Security;
using SouqCore.Server.Telemetry;

var builder = WebApplication.CreateBuilder(args);

// Honor cloud platform PORT (Render, Railway, Fly, Cloud Run) when ASPNETCORE_URLS is not explicitly set
var configuredUrls = Environment.GetEnvironmentVariable("ASPNETCORE_URLS");
var rawPort = Environment.GetEnvironmentVariable("PORT");
if (string.IsNullOrWhiteSpace(configuredUrls) &&
    int.TryParse(rawPort, out var boundPort) &&
    boundPort is > 0 and <= 65535)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{boundPort}");
}

builder.Host.UseSerilog((context, services, configuration) =>
{
    configuration
        .ReadFrom.Configuration(context.Configuration)
        .ReadFrom.Services(services)
        .Enrich.FromLogContext()
        .Enrich.WithProperty("Application", "SouqCore.Server")
        .Enrich.WithProperty("Environment", context.HostingEnvironment.EnvironmentName)
        .WriteTo.Console();

    var seqUrl = context.Configuration["Serilog:SeqServerUrl"];
    if (context.HostingEnvironment.IsDevelopment() && !string.IsNullOrWhiteSpace(seqUrl))
    {
        configuration.WriteTo.Seq(
            seqUrl.Trim(),
            apiKey: context.Configuration["Serilog:SeqApiKey"],
            queueSizeLimit: 2000);
    }
});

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

var allowedOrigins = CorsOriginHelpers.ResolveAllowedOrigins(builder.Configuration);

builder.Services.AddCors(options =>
{
    options.AddPolicy("SouqCoreFrontend", policy =>
        policy
            .SetIsOriginAllowed(origin =>
            {
                var normalizedOrigin = origin.Trim().TrimEnd('/');
                if (allowedOrigins.Contains(normalizedOrigin, StringComparer.OrdinalIgnoreCase))
                    return true;
                if (builder.Environment.IsDevelopment() && Uri.TryCreate(normalizedOrigin, UriKind.Absolute, out var uri))
                {
                    if (uri.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.Equals("127.0.0.1", StringComparison.OrdinalIgnoreCase)
                        || uri.Host.Equals("10.0.2.2", StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                    if (System.Net.IPAddress.TryParse(uri.Host, out var ip) &&
                        ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork)
                    {
                        var bytes = ip.GetAddressBytes();
                        return bytes[0] == 10
                            || (bytes[0] == 192 && bytes[1] == 168)
                            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31);
                    }
                }
                return false;
            })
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
        problem.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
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
    options.ForwardLimit = 1;
    if (builder.Configuration.GetValue<bool>("ReverseProxy:TrustForwardedHeaders"))
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();
    }
});

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "SouqCore Multi-Vendor Marketplace API";
        document.Info.Version = "v1";
        document.Info.Description =
            "Enterprise multi-vendor marketplace REST API featuring Clean Architecture, CQRS, atomic sub-order splitting, dual-layer stock concurrency, append-only ledger, Paymob/Stripe settlement, and System Control Plane.";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "Paste a JWT access token from /api/v1/auth/login or /api/v1/auth/demo-login."
        };
        return Task.CompletedTask;
    });
});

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
    context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";

    var reqPath = context.Request.Path.Value ?? string.Empty;
    if (reqPath.StartsWith("/images/", StringComparison.OrdinalIgnoreCase) ||
        reqPath.StartsWith("/uploads/", StringComparison.OrdinalIgnoreCase))
    {
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["Cross-Origin-Resource-Policy"] = "cross-origin";
            if (!context.Response.Headers.ContainsKey("Cache-Control"))
            {
                context.Response.Headers["Cache-Control"] = "public, max-age=3600";
            }

            var vary = context.Response.Headers.Vary.ToString();
            if (!vary.Contains("Origin", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.Headers.Append("Vary", "Origin");
            }

            // Prevent same-origin HTML <img> cache entries from missing ACAO on subsequent cross-origin CanvasKit XHR loads.
            if (!context.Response.Headers.ContainsKey("Access-Control-Allow-Origin"))
            {
                context.Response.Headers["Access-Control-Allow-Origin"] = "*";
            }

            return Task.CompletedTask;
        });
    }

    if (reqPath.StartsWith("/api/v1/auth", StringComparison.OrdinalIgnoreCase) ||
        (reqPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
         context.Request.Headers.ContainsKey("Authorization")))
    {
        context.Response.Headers["Cache-Control"] = "no-store";
    }
    else if (!reqPath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase) &&
             !reqPath.StartsWith("/hubs/", StringComparison.OrdinalIgnoreCase) &&
             (!Path.HasExtension(reqPath) || reqPath.Equals("/index.html", StringComparison.OrdinalIgnoreCase)))
    {
        context.Response.OnStarting(() =>
        {
            if (!context.Response.Headers.ContainsKey("Cache-Control"))
            {
                context.Response.Headers["Cache-Control"] = "no-cache, must-revalidate";
            }
            return Task.CompletedTask;
        });
    }

    await next();
});

app.UseCors("SouqCoreFrontend");

var uploadsRoot = Path.Combine(AppContext.BaseDirectory, "wwwroot", "uploads");
Directory.CreateDirectory(uploadsRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsRoot),
    RequestPath = "/uploads"
});

var clientImagesRoot = Path.GetFullPath(Path.Combine(app.Environment.ContentRootPath, "..", "souqcore.client", "public", "images"));
if (Directory.Exists(clientImagesRoot))
{
    app.UseStaticFiles(new StaticFileOptions
    {
        FileProvider = new PhysicalFileProvider(clientImagesRoot),
        RequestPath = "/images"
    });
}

app.UseDefaultFiles();
app.UseStaticFiles();
app.MapStaticAssets();

if (app.Environment.IsDevelopment())
{
    if (!app.Environment.IsEnvironment("Testing") && OperatingSystem.IsWindows())
    {
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            _ = Task.Run(async () =>
            {
                try
                {
                    var sdkAdb = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                        "Android", "Sdk", "platform-tools", "adb.exe");
                    var adbExe = File.Exists(sdkAdb) ? sdkAdb : "adb";
                    foreach (var port in new[] { 5261, 5265 })
                    {
                        using var proc = Process.Start(new ProcessStartInfo
                        {
                            FileName = adbExe,
                            Arguments = $"reverse tcp:{port} tcp:{port}",
                            CreateNoWindow = true,
                            UseShellExecute = false,
                            RedirectStandardOutput = true,
                            RedirectStandardError = true
                        });
                        if (proc is not null)
                        {
                            await proc.WaitForExitAsync();
                        }
                    }
                }
                catch
                {
                    // Ignore when no Android USB device or adb is present
                }
            });
        });
    }
}
else if (!app.Environment.IsEnvironment("Testing"))
{
    app.UseHsts();
}

if (!app.Environment.IsDevelopment() && !app.Environment.IsEnvironment("Testing") &&
    app.Configuration.GetValue<bool>("HttpsRedirection:Enabled"))
{
    app.UseHttpsRedirection();
}

app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    // Defense in depth: restrict /openapi and /scalar dev portals to loopback or Admin even when bound on 0.0.0.0
    app.Use(async (context, next) =>
    {
        var reqPath = context.Request.Path.Value ?? string.Empty;
        if (reqPath.StartsWith("/openapi", StringComparison.OrdinalIgnoreCase) ||
            reqPath.StartsWith("/scalar", StringComparison.OrdinalIgnoreCase))
        {
            var isLoopback = DevLocalhostHangfireAuthorizationFilter.IsLoopbackAddress(context.Connection.RemoteIpAddress);
            var isAdmin = context.User.Identity?.IsAuthenticated == true &&
                          context.User.IsInRole(nameof(UserRole.Admin));
            if (!isLoopback && !isAdmin)
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        await next();
    });

    app.MapOpenApi();
    app.MapScalarApiReference(options =>
    {
        options
            .WithTitle("SouqCore API v1 — Developer Reference")
            .WithTheme(ScalarTheme.Kepler)
            .AddPreferredSecuritySchemes("Bearer");
    });

    if (!string.Equals(app.Configuration["Hangfire:Enabled"], "false", StringComparison.OrdinalIgnoreCase))
    {
        app.MapHangfireDashboard("/hangfire", new Hangfire.DashboardOptions
        {
            Authorization = [new DevLocalhostHangfireAuthorizationFilter()],
            DashboardTitle = "SouqCore Background Jobs",
            AppPath = "https://localhost:4200"
        }).AllowAnonymous();
    }
}

app.MapGet("/health/live", () =>
    Results.Ok(new { status = "Live", timestampUtc = DateTimeOffset.UtcNow }))
    .AllowAnonymous();

app.MapGet("/health/ready", async (IInfrastructureHealthReader healthReader, CancellationToken ct) =>
{
    var report = await healthReader.CheckHealthAsync(ct);
    var redisHealthy = report.Redis is "Healthy" or "Disabled";
    var ready = report.Database == "Healthy" && redisHealthy;
    return Results.Json(
        new
        {
            status = ready ? "Ready" : "Degraded",
            database = report.Database,
            redis = report.Redis,
            timestampUtc = DateTimeOffset.UtcNow
        },
        statusCode: ready ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
}).AllowAnonymous();

app.MapGet("/api/health", async (IInfrastructureHealthReader healthReader, CancellationToken ct) =>
{
    var report = await healthReader.CheckHealthAsync(ct);
    var statusCode = report.Status == "Healthy" ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable;
    return Results.Json(report, statusCode: statusCode);
}).AllowAnonymous();

app.MapControllers();
app.MapHub<SouqCoreHub>(SouqCoreHub.HubPath);
app.Map("/api/{**slug}", (HttpContext ctx) =>
{
    var problem = new ProblemDetails
    {
        Status = StatusCodes.Status404NotFound,
        Title = "Endpoint Not Found",
        Detail = $"No API endpoint matches '{ctx.Request.Path}'.",
        Type = "https://souqcore.dev/errors/endpoint-not-found",
        Instance = ctx.Request.Path
    };
    problem.Extensions["code"] = "ENDPOINT_NOT_FOUND";
    problem.Extensions["traceId"] = Activity.Current?.Id ?? ctx.TraceIdentifier;
    return Results.Json(problem, statusCode: StatusCodes.Status404NotFound);
}).AllowAnonymous();
app.MapFallbackToFile("/index.html");

app.Run();

public partial class Program;
