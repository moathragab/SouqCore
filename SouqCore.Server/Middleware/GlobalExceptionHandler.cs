using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using SouqCore.Application.Common;
using SouqCore.Domain.Common;

namespace SouqCore.Server.Middleware;

/// <summary>
/// Converts Domain, Application, and unexpected exceptions into RFC 9457 ProblemDetails responses.
/// </summary>
internal sealed class GlobalExceptionHandler(
    IHostEnvironment environment,
    ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title, errorCode, detail, extensions) = MapException(exception);

        if (statusCode >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled server exception for {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }
        else
        {
            logger.LogWarning("Handled {StatusCode} ({ErrorCode}) for {Method} {Path}: {Message}",
                statusCode, errorCode, httpContext.Request.Method, httpContext.Request.Path, exception.Message);
        }

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Type = $"https://souqcore.dev/errors/{errorCode.ToLowerInvariant().Replace('_', '-')}",
            Instance = httpContext.Request.Path
        };

        problem.Extensions["code"] = errorCode;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (extensions is not null)
        {
            foreach (var kvp in extensions)
            {
                problem.Extensions[kvp.Key] = kvp.Value;
            }
        }

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }

    private (int StatusCode, string Title, string Code, string Detail, Dictionary<string, object?>? Extensions) MapException(Exception ex) =>
        ex switch
        {
            ValidationFailureException v => (
                StatusCodes.Status400BadRequest,
                "Validation Failed",
                "VALIDATION_FAILED",
                v.Message,
                new Dictionary<string, object?> { ["errors"] = v.Errors }),

            UnauthorizedAppException u => (
                StatusCodes.Status401Unauthorized,
                "Unauthorized",
                u.Code,
                u.Message,
                null),

            ForbiddenAppException f => (
                StatusCodes.Status403Forbidden,
                "Forbidden",
                f.Code,
                f.Message,
                null),

            NotFoundAppException n => (
                StatusCodes.Status404NotFound,
                "Resource Not Found",
                n.Code,
                n.Message,
                null),

            ConflictAppException c => (
                StatusCodes.Status409Conflict,
                "Conflict",
                c.Code,
                c.Message,
                null),

            InsufficientStockException s => (
                StatusCodes.Status409Conflict,
                "Insufficient Stock",
                s.Code,
                s.Message,
                new Dictionary<string, object?>
                {
                    ["productId"] = s.ProductId,
                    ["requested"] = s.Requested,
                    ["available"] = s.Available
                }),

            InvalidStateTransitionException t => (
                StatusCodes.Status409Conflict,
                "Invalid State Transition",
                t.Code,
                t.Message,
                null),

            DomainRuleViolationException d when d.Code.EndsWith("_OWNERSHIP_DENIED", StringComparison.Ordinal) => (
                StatusCodes.Status403Forbidden,
                "Ownership Denied",
                d.Code,
                d.Message,
                null),

            DomainRuleViolationException d => (
                StatusCodes.Status422UnprocessableEntity,
                "Domain Rule Violation",
                d.Code,
                d.Message,
                null),

            BadHttpRequestException b => (
                StatusCodes.Status400BadRequest,
                "Bad Request",
                "BAD_REQUEST",
                b.Message,
                null),

            System.Text.Json.JsonException => (
                StatusCodes.Status400BadRequest,
                "Invalid JSON",
                "INVALID_JSON",
                "Request payload is not valid JSON.",
                null),

            _ => (
                StatusCodes.Status500InternalServerError,
                "Internal Server Error",
                "INTERNAL_ERROR",
                environment.IsDevelopment()
                    ? ex.Message
                    : "An unexpected error occurred while processing the request.",
                null)
        };
}
