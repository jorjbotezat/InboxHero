using Microsoft.AspNetCore.Mvc;

namespace InboxHero.Shared.Tests.Exceptions;

public sealed class DomainExceptionsTests
{
    [Fact]
    public void DomainException_ConstructorsAndProperties_SetExpectedValues()
    {
        var inner = new InvalidOperationException("inner");
        var defaultEx = new TestDomainException();
        var msgEx = new TestDomainException("domain rule broken")
        {
            AggregateType = "Campaign",
            AggregateId = 42
        };
        var innerEx = new TestDomainException("wrapped", inner);

        defaultEx.Message.Should().NotBeNullOrEmpty();
        defaultEx.AggregateType.Should().BeNull();
        defaultEx.AggregateId.Should().BeNull();

        msgEx.Message.Should().Be("domain rule broken");
        msgEx.AggregateType.Should().Be("Campaign");
        msgEx.AggregateId.Should().Be(42);

        innerEx.Message.Should().Be("wrapped");
        innerEx.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public async Task DomainExceptionHandler_WhenDifferentException_ReturnsFalse()
    {
        var handler = new DomainException.Handler(NullLogger<DomainException.Handler>.Instance);
        var context = CreateHttpContext();

        var handled = await handler.TryHandleAsync(context, new InvalidOperationException("nope"), TestContext.Current.CancellationToken);

        handled.Should().BeFalse();
    }

    [Fact]
    public async Task DomainExceptionHandler_WithAndWithoutAggregateMetadata_Writes422ProblemDetails()
    {
        var handler = new DomainException.Handler(NullLogger<DomainException.Handler>.Instance);

        var withMetadata = CreateHttpContext("/api/campaigns/send");
        var exWithMetadata = new TestDomainException("Cannot send archived campaign")
        {
            AggregateType = "Campaign",
            AggregateId = "camp-123"
        };

        var handledWithMetadata = await handler.TryHandleAsync(withMetadata, exWithMetadata, TestContext.Current.CancellationToken);

        handledWithMetadata.Should().BeTrue();
        withMetadata.Response.StatusCode.Should().Be(StatusCodes.Status422UnprocessableEntity);
        using var docWith = await ReadResponseJsonAsync(withMetadata);
        docWith.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/422");
        docWith.RootElement.GetProperty("title").GetString().Should().Be("Domain Rule Violation");
        docWith.RootElement.GetProperty("status").GetInt32().Should().Be(422);
        docWith.RootElement.GetProperty("detail").GetString().Should().Be("Cannot send archived campaign");
        docWith.RootElement.GetProperty("instance").GetString().Should().Be("/api/campaigns/send");
        docWith.RootElement.GetProperty("aggregateType").GetString().Should().Be("Campaign");
        docWith.RootElement.GetProperty("aggregateId").GetString().Should().Be("camp-123");

        var withoutMetadata = CreateHttpContext("/api/campaigns/send");
        var exWithoutMetadata = new TestDomainException("Simple violation");

        var handledWithoutMetadata = await handler.TryHandleAsync(withoutMetadata, exWithoutMetadata, TestContext.Current.CancellationToken);

        handledWithoutMetadata.Should().BeTrue();
        using var docWithout = await ReadResponseJsonAsync(withoutMetadata);
        docWithout.RootElement.TryGetProperty("aggregateType", out _).Should().BeFalse();
        docWithout.RootElement.TryGetProperty("aggregateId", out _).Should().BeFalse();
    }

    [Fact]
    public void ConflictException_ConstructorsAndProperties_SetExpectedValues()
    {
        var inner = new InvalidOperationException("dup");
        var defaultEx = new ConflictException();
        var msgEx = new ConflictException("Email already exists")
        {
            ConflictingProperty = "Email",
            ConflictingValue = "a@b.com"
        };
        var innerEx = new ConflictException("Duplicate", inner);

        defaultEx.Message.Should().Be("A conflict occurred.");
        msgEx.Message.Should().Be("Email already exists");
        msgEx.ConflictingProperty.Should().Be("Email");
        msgEx.ConflictingValue.Should().Be("a@b.com");
        innerEx.Message.Should().Be("Duplicate");
        innerEx.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public async Task ConflictExceptionHandler_HandlesMatchingAndNonMatchingExceptions()
    {
        var handler = new ConflictException.Handler(NullLogger<ConflictException.Handler>.Instance);

        var nonMatching = CreateHttpContext();
        (await handler.TryHandleAsync(nonMatching, new ArgumentException("bad"), TestContext.Current.CancellationToken)).Should().BeFalse();

        var withDetails = CreateHttpContext("/api/contacts");
        var exWithDetails = new ConflictException("Duplicate email")
        {
            ConflictingProperty = "email",
            ConflictingValue = "user@example.com"
        };
        (await handler.TryHandleAsync(withDetails, exWithDetails, TestContext.Current.CancellationToken)).Should().BeTrue();
        withDetails.Response.StatusCode.Should().Be(StatusCodes.Status409Conflict);
        using var docWith = await ReadResponseJsonAsync(withDetails);
        docWith.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/409");
        docWith.RootElement.GetProperty("title").GetString().Should().Be("Conflict");
        docWith.RootElement.GetProperty("status").GetInt32().Should().Be(409);
        docWith.RootElement.GetProperty("detail").GetString().Should().Be("Duplicate email");
        docWith.RootElement.GetProperty("conflictingProperty").GetString().Should().Be("email");
        docWith.RootElement.GetProperty("conflictingValue").GetString().Should().Be("user@example.com");

        var withoutDetails = CreateHttpContext("/api/contacts");
        (await handler.TryHandleAsync(withoutDetails, new ConflictException(), TestContext.Current.CancellationToken)).Should().BeTrue();
        using var docWithout = await ReadResponseJsonAsync(withoutDetails);
        docWithout.RootElement.TryGetProperty("conflictingProperty", out _).Should().BeFalse();
        docWithout.RootElement.TryGetProperty("conflictingValue", out _).Should().BeFalse();
    }

    [Fact]
    public void ForbiddenException_ConstructorsAndProperties_SetExpectedValues()
    {
        var inner = new UnauthorizedAccessException("denied");
        var defaultEx = new ForbiddenException();
        var msgEx = new ForbiddenException("Cannot delete tenant")
        {
            Resource = "Tenant",
            Action = "Delete"
        };
        var innerEx = new ForbiddenException("Denied", inner);

        defaultEx.Message.Should().Be("Access to this resource is forbidden.");
        msgEx.Message.Should().Be("Cannot delete tenant");
        msgEx.Resource.Should().Be("Tenant");
        msgEx.Action.Should().Be("Delete");
        innerEx.Message.Should().Be("Denied");
        innerEx.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public async Task ForbiddenExceptionHandler_HandlesMatchingAndNonMatchingExceptions()
    {
        var handler = new ForbiddenException.Handler(NullLogger<ForbiddenException.Handler>.Instance);

        var nonMatching = CreateHttpContext();
        (await handler.TryHandleAsync(nonMatching, new InvalidOperationException(), TestContext.Current.CancellationToken)).Should().BeFalse();

        var withDetails = CreateHttpContext("/api/tenants/1");
        var exWithDetails = new ForbiddenException("Access denied")
        {
            Resource = "Tenant",
            Action = "Delete"
        };
        (await handler.TryHandleAsync(withDetails, exWithDetails, TestContext.Current.CancellationToken)).Should().BeTrue();
        withDetails.Response.StatusCode.Should().Be(StatusCodes.Status403Forbidden);
        using var docWith = await ReadResponseJsonAsync(withDetails);
        docWith.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/403");
        docWith.RootElement.GetProperty("title").GetString().Should().Be("Forbidden");
        docWith.RootElement.GetProperty("status").GetInt32().Should().Be(403);
        docWith.RootElement.GetProperty("detail").GetString().Should().Be("Access denied");
        docWith.RootElement.GetProperty("resource").GetString().Should().Be("Tenant");
        docWith.RootElement.GetProperty("action").GetString().Should().Be("Delete");

        var withoutDetails = CreateHttpContext("/api/tenants/1");
        (await handler.TryHandleAsync(withoutDetails, new ForbiddenException(), TestContext.Current.CancellationToken)).Should().BeTrue();
        using var docWithout = await ReadResponseJsonAsync(withoutDetails);
        docWithout.RootElement.TryGetProperty("resource", out _).Should().BeFalse();
        docWithout.RootElement.TryGetProperty("action", out _).Should().BeFalse();
    }

    [Fact]
    public void ValidationException_Constructors_SetMessageAndErrorsDictionary()
    {
        var defaultEx = new ValidationException();
        var msgEx = new ValidationException("Custom validation failure");
        var dict = new Dictionary<string, string[]> { ["Name"] = ["Required"] };
        var dictEx = new ValidationException(dict);
        var singleEx = new ValidationException("Email", "Invalid email format");

        defaultEx.Message.Should().Be("One or more validation errors occurred.");
        defaultEx.Errors.Should().BeEmpty();

        msgEx.Message.Should().Be("Custom validation failure");
        msgEx.Errors.Should().BeEmpty();

        dictEx.Message.Should().Be("One or more validation errors occurred.");
        dictEx.Errors.Should().BeSameAs(dict);

        singleEx.Message.Should().Be("One or more validation errors occurred.");
        singleEx.Errors.Should().ContainKey("Email")
            .WhoseValue.Should().ContainSingle().Which.Should().Be("Invalid email format");
    }

    [Fact]
    public async Task ValidationExceptionHandler_HandlesMatchingAndNonMatchingExceptions()
    {
        var handler = new ValidationException.Handler(NullLogger<ValidationException.Handler>.Instance);

        var nonMatching = CreateHttpContext();
        (await handler.TryHandleAsync(nonMatching, new InvalidOperationException(), TestContext.Current.CancellationToken)).Should().BeFalse();

        var context = CreateHttpContext("/api/segments");
        var ex = new ValidationException("Name", "Name is required");
        (await handler.TryHandleAsync(context, ex, TestContext.Current.CancellationToken)).Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status422UnprocessableEntity);

        using var doc = await ReadResponseJsonAsync(context);
        doc.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/422");
        doc.RootElement.GetProperty("title").GetString().Should().Be("Validation Error");
        doc.RootElement.GetProperty("status").GetInt32().Should().Be(422);
        doc.RootElement.GetProperty("detail").GetString().Should().Be("One or more validation errors occurred.");
        doc.RootElement.GetProperty("errors").GetProperty("Name")[0].GetString().Should().Be("Name is required");
    }

    [Fact]
    public void BadRequestException_ConstructorsAndProperties_SetExpectedValues()
    {
        var inner = new FormatException("bad format");
        var defaultEx = new BadRequestException();
        var msgEx = new BadRequestException("Invalid payload")
        {
            AdditionalData = new Dictionary<string, object> { ["field"] = "email" }
        };
        var innerEx = new BadRequestException("Parse failed", inner);

        defaultEx.Message.Should().Be("The request is invalid.");
        msgEx.Message.Should().Be("Invalid payload");
        msgEx.AdditionalData.Should().ContainKey("field").WhoseValue.Should().Be("email");
        innerEx.Message.Should().Be("Parse failed");
        innerEx.InnerException.Should().BeSameAs(inner);
    }

    [Fact]
    public async Task BadRequestExceptionHandler_HandlesMatchingAndNonMatchingExceptions()
    {
        var handler = new BadRequestException.Handler(NullLogger<BadRequestException.Handler>.Instance);

        var nonMatching = CreateHttpContext();
        (await handler.TryHandleAsync(nonMatching, new InvalidOperationException(), TestContext.Current.CancellationToken)).Should().BeFalse();

        var withData = CreateHttpContext("/api/imports");
        var exWithData = new BadRequestException("Invalid CSV")
        {
            AdditionalData = new Dictionary<string, object> { ["row"] = 5 }
        };
        (await handler.TryHandleAsync(withData, exWithData, TestContext.Current.CancellationToken)).Should().BeTrue();
        withData.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
        using var docWith = await ReadResponseJsonAsync(withData);
        docWith.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/400");
        docWith.RootElement.GetProperty("title").GetString().Should().Be("Bad Request");
        docWith.RootElement.GetProperty("status").GetInt32().Should().Be(400);
        docWith.RootElement.GetProperty("detail").GetString().Should().Be("Invalid CSV");
        docWith.RootElement.GetProperty("row").GetInt32().Should().Be(5);

        var withoutData = CreateHttpContext("/api/imports");
        (await handler.TryHandleAsync(withoutData, new BadRequestException(), TestContext.Current.CancellationToken)).Should().BeTrue();
        withoutData.Response.StatusCode.Should().Be(StatusCodes.Status400BadRequest);
    }

    [Fact]
    public async Task NotFoundExceptionAndHandler_SetMessageAndWrite404ProblemDetails()
    {
        var handler = new NotFoundException.Handler(NullLogger<NotFoundException.Handler>.Instance);

        var nonMatching = CreateHttpContext();
        (await handler.TryHandleAsync(nonMatching, new InvalidOperationException(), TestContext.Current.CancellationToken)).Should().BeFalse();

        var context = CreateHttpContext("/api/templates/99");
        var ex = new NotFoundException("Template 99 was not found.");
        ex.Message.Should().Be("Template 99 was not found.");

        (await handler.TryHandleAsync(context, ex, TestContext.Current.CancellationToken)).Should().BeTrue();
        context.Response.StatusCode.Should().Be(StatusCodes.Status404NotFound);

        using var doc = await ReadResponseJsonAsync(context);
        doc.RootElement.GetProperty("type").GetString().Should().Be("https://httpstatuses.com/404");
        doc.RootElement.GetProperty("title").GetString().Should().Be("Not Found");
        doc.RootElement.GetProperty("status").GetInt32().Should().Be(404);
        doc.RootElement.GetProperty("detail").GetString().Should().Be("Template 99 was not found.");
        doc.RootElement.GetProperty("instance").GetString().Should().Be("/api/templates/99");
    }

    [Fact]
    public void TenantNotFoundException_Constructors_SetExpectedMessagesAndInnerException()
    {
        var inner = new InvalidOperationException("missing header");
        var defaultEx = new TenantNotFoundException();
        var msgEx = new TenantNotFoundException("Custom tenant error");
        var innerEx = new TenantNotFoundException("Wrapped tenant error", inner);

        defaultEx.Message.Should().Be("Tenant ID is missing or invalid in the request");
        msgEx.Message.Should().Be("Custom tenant error");
        innerEx.Message.Should().Be("Wrapped tenant error");
        innerEx.InnerException.Should().BeSameAs(inner);
    }

    private static DefaultHttpContext CreateHttpContext(string path = "/api/test")
    {
        var services = new ServiceCollection()
            .AddLogging()
            .BuildServiceProvider();

        return new DefaultHttpContext
        {
            RequestServices = services,
            Request = { Path = path },
            Response = { Body = new MemoryStream() }
        };
    }

    private static async Task<JsonDocument> ReadResponseJsonAsync(HttpContext context)
    {
        context.Response.Body.Seek(0, SeekOrigin.Begin);
        return await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: TestContext.Current.CancellationToken);
    }

    private sealed class TestDomainException : DomainException
    {
        public TestDomainException()
        {
        }

        public TestDomainException(string message)
            : base(message)
        {
        }

        public TestDomainException(string message, Exception innerException)
            : base(message, innerException)
        {
        }
    }
}
