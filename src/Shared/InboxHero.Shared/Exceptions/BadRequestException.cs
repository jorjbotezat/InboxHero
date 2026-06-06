using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Exceptions;

/// <summary>
/// Exception thrown when a bad request occurs
/// </summary>
public sealed class BadRequestException : Exception
{
    public BadRequestException()
        : base("The request is invalid.")
    {
    }

    public BadRequestException(string message)
        : base(message)
    {
    }

    public BadRequestException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public IDictionary<string, object>? AdditionalData { get; init; }

    public sealed class Handler(ILogger<Handler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            var isBadRequest = exception is BadRequestException;
            var isArgumentException = exception is ArgumentException;

            if (!isBadRequest && !isArgumentException)
            {
                return false;
            }

            logger.LogWarning(
                exception,
                "[{Handler}] Bad request exception occurred: {Message}",
                nameof(Handler),
                exception.Message
            );

            var problemDetails = new ProblemDetails
            {
                Type = "https://httpstatuses.com/400",
                Title = "Bad Request",
                Status = StatusCodes.Status400BadRequest,
                Detail = exception.Message,
                Instance = httpContext.Request.Path
            };

            if (isBadRequest && exception is BadRequestException badRequestException && badRequestException.AdditionalData is not null)
            {
                foreach (var (key, value) in badRequestException.AdditionalData)
                {
                    problemDetails.Extensions[key] = value;
                }
            }

            await TypedResults
                .BadRequest(problemDetails)
                .ExecuteAsync(httpContext);

            return true;
        }
    }
}
