using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS_PRoject_Backend.Middleware;

/// <summary>
/// Converts domain exceptions and concurrency conflicts into standardized RFC 7807 ProblemDetails JSON responses.
/// Never leaks stack traces or sensitive values outside Development.
/// </summary>
public class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ILogger<GlobalExceptionHandler> _logger;
    private readonly IHostEnvironment _env;

    public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger, IHostEnvironment env)
    {
        _logger = logger;
        _env = env;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        var (statusCode, title) = exception switch
        {
            BusinessRuleException       => (StatusCodes.Status400BadRequest, "Validation or Business Rule Error"),
            ArgumentException           => (StatusCodes.Status400BadRequest, "Invalid Request"),
            UnauthorizedDomainException => (StatusCodes.Status401Unauthorized, "Unauthorized"),
            ForbiddenException          => (StatusCodes.Status403Forbidden, "Access Denied"),
            NotFoundException           => (StatusCodes.Status404NotFound, "Resource Not Found"),
            ConflictException           => (StatusCodes.Status409Conflict, "Resource Conflict"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "Concurrency Conflict"),
            _                           => (StatusCodes.Status500InternalServerError, "Server Error")
        };

        if (statusCode >= 500)
        {
            _logger.LogError(exception, "Unhandled exception on {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);
        }

        var detail = statusCode >= 500 && !_env.IsDevelopment()
            ? "An unexpected error occurred. Please try again later."
            : exception.Message;

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Title = title,
            Detail = detail,
            Instance = httpContext.Request.Path
        };

        httpContext.Response.StatusCode = statusCode;
        await httpContext.Response.WriteAsJsonAsync(problem, cancellationToken);
        return true;
    }
}
