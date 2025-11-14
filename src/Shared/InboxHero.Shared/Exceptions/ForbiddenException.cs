using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Exceptions;

/// <summary>
/// Exception thrown when access to a resource is forbidden
/// </summary>
public sealed class ForbiddenException : Exception
{
    public ForbiddenException()
        : base("Access to this resource is forbidden.")
    {
    }

    public ForbiddenException(string message)
        : base(message)
    {
    }

    public ForbiddenException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public string? Resource { get; init; }
    public string? Action { get; init; }

    /// <summary>
    /// Handler for ForbiddenException
    /// </summary>
    public sealed class Handler(ILogger<Handler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            if (exception is not ForbiddenException forbiddenException)
            {
                return false;
            }

            logger.LogWarning(
                exception,
                "[{Handler}] Forbidden exception occurred: {Message}. Resource: {Resource}, Action: {Action}",
                nameof(Handler),
                forbiddenException.Message,
                forbiddenException.Resource ?? "N/A",
                forbiddenException.Action ?? "N/A"
            );

            var problemDetails = new ProblemDetails
            {
                Type = "https://httpstatuses.com/403",
                Title = "Forbidden",
                Status = StatusCodes.Status403Forbidden,
                Detail = forbiddenException.Message,
                Instance = httpContext.Request.Path
            };

            if (forbiddenException.Resource is not null)
            {
                problemDetails.Extensions["resource"] = forbiddenException.Resource;
            }

            if (forbiddenException.Action is not null)
            {
                problemDetails.Extensions["action"] = forbiddenException.Action;
            }

            await TypedResults
                .Problem(problemDetails)
                .ExecuteAsync(httpContext);

            return true;
        }
    }
}
