using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Exceptions;

/// <summary>
/// Exception thrown when a conflict occurs (e.g., duplicate resource)
/// </summary>
public sealed class ConflictException : Exception
{
    public ConflictException()
        : base("A conflict occurred.")
    {
    }

    public ConflictException(string message)
        : base(message)
    {
    }

    public ConflictException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public string? ConflictingProperty { get; init; }
    public object? ConflictingValue { get; init; }

    /// <summary>
    /// Handler for ConflictException
    /// </summary>
    public sealed class Handler(ILogger<Handler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            if (exception is not ConflictException conflictException)
            {
                return false;
            }

            logger.LogWarning(
                exception,
                "[{Handler}] Conflict exception occurred: {Message}. Property: {Property}, Value: {Value}",
                nameof(Handler),
                conflictException.Message,
                conflictException.ConflictingProperty ?? "N/A",
                conflictException.ConflictingValue ?? "N/A"
            );

            var problemDetails = new ProblemDetails
            {
                Type = "https://httpstatuses.com/409",
                Title = "Conflict",
                Status = StatusCodes.Status409Conflict,
                Detail = conflictException.Message,
                Instance = httpContext.Request.Path
            };

            if (conflictException.ConflictingProperty is not null)
            {
                problemDetails.Extensions["conflictingProperty"] = conflictException.ConflictingProperty;
            }

            if (conflictException.ConflictingValue is not null)
            {
                problemDetails.Extensions["conflictingValue"] = conflictException.ConflictingValue;
            }

            await TypedResults
                .Conflict(problemDetails)
                .ExecuteAsync(httpContext);

            return true;
        }
    }
}
