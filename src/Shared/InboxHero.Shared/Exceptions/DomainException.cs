using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace InboxHero.Shared.Exceptions;

/// <summary>
/// Base class for domain-specific exceptions
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException()
        : base()
    {
    }

    protected DomainException(string message)
        : base(message)
    {
    }

    protected DomainException(string message, Exception innerException)
        : base(message, innerException)
    {
    }


    public string? AggregateType { get; init; }


    public object? AggregateId { get; init; }

    public sealed class Handler(ILogger<Handler> logger) : IExceptionHandler
    {
        public async ValueTask<bool> TryHandleAsync(
            HttpContext httpContext,
            Exception exception,
            CancellationToken cancellationToken)
        {
            if (exception is not DomainException domainException)
            {
                return false;
            }

            logger.LogWarning(
                exception,
                "[{Handler}] Domain exception occurred: {Message}. Aggregate: {AggregateType}, Id: {AggregateId}",
                nameof(Handler),
                domainException.Message,
                domainException.AggregateType ?? "N/A",
                domainException.AggregateId ?? "N/A"
            );

            var problemDetails = new ProblemDetails
            {
                Type = "https://httpstatuses.com/422",
                Title = "Domain Rule Violation",
                Status = StatusCodes.Status422UnprocessableEntity,
                Detail = domainException.Message,
                Instance = httpContext.Request.Path
            };

            if (domainException.AggregateType is not null)
            {
                problemDetails.Extensions["aggregateType"] = domainException.AggregateType;
            }

            if (domainException.AggregateId is not null)
            {
                problemDetails.Extensions["aggregateId"] = domainException.AggregateId;
            }

            await TypedResults
                .UnprocessableEntity(problemDetails)
                .ExecuteAsync(httpContext);

            return true;
        }
    }
}
