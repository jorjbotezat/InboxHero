using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Exceptions;

public sealed class NotFoundException(string message) : Exception(message)
{
    /// <summary>
    /// Handler for NotFoundException
    /// </summary>
    public sealed class Handler(ILogger<Handler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is not NotFoundException notFoundException)
            {
                return false;
            }

            logger.LogWarning(
                exception,
                "[{Handler}] Not found exception occurred: {Message}",
                nameof(Handler),
                notFoundException.Message
            );

            var problemDetails = new ProblemDetails
            {
                Type = "https://httpstatuses.com/404",
                Title = "Not Found",
                Status = StatusCodes.Status404NotFound,
                Detail = notFoundException.Message,
                Instance = httpContext.Request.Path
            };

            await TypedResults
              .NotFound(problemDetails)
              .ExecuteAsync(httpContext);

            return true;
        }
    }
}
