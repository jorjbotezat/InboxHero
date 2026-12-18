using System.ComponentModel.DataAnnotations;

using InboxHero.Shared.Endpoints;
using InboxHero.Shared.Validation;

using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;

namespace InboxHero.Shared.Tests.Validation;

public sealed class ValidationAndHelpersTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("""{"key":"value"}""")]
    [InlineData("""[1,2,3]""")]
    public void ValidJsonAttribute_WhenNullBlankOrObjectOrArray_ReturnsSuccess(string? input)
    {
        var attr = new ValidJsonAttribute();

        var result = attr.GetValidationResult(input, new ValidationContext(new object()));

        result.Should().Be(ValidationResult.Success);
    }

    [Fact]
    public void ValidJsonAttribute_WhenNonStringOrPrimitiveOrMalformed_ReturnsValidationError()
    {
        var attr = new ValidJsonAttribute();
        var ctx = new ValidationContext(new object());

        var nonStringResult = attr.GetValidationResult(123, ctx);
        nonStringResult.Should().NotBeNull();
        nonStringResult.ErrorMessage.Should().Be("JSON content must be a string");

        var primitiveResult = attr.GetValidationResult("\"hello\"", ctx);
        primitiveResult.Should().NotBeNull();
        primitiveResult.ErrorMessage.Should().Be("JSON content must be a valid JSON object or array");

        var invalidResult = attr.GetValidationResult("{broken", ctx);
        invalidResult.Should().NotBeNull();
        invalidResult.ErrorMessage.Should().StartWith("Invalid JSON format:");
    }

    [Fact]
    public void ValidHtmlAttribute_ValidatesNullNonStringEmptySecurityAndTags()
    {
        var attr = new ValidHtmlAttribute();
        var ctx = new ValidationContext(new object());

        attr.GetValidationResult(null, ctx)!.ErrorMessage.Should().Be("HTML content cannot be null");
        attr.GetValidationResult(42, ctx)!.ErrorMessage.Should().Be("HTML content must be a string");
        attr.GetValidationResult("   ", ctx)!.ErrorMessage.Should().Be("HTML content cannot be empty");
        attr.GetValidationResult("<p>ok</p><script>alert(1)</script>", ctx)!.ErrorMessage
            .Should().Be("HTML content cannot contain script tags");
        attr.GetValidationResult("<button onclick=\"steal()\">Click</button>", ctx)!.ErrorMessage
            .Should().Be("HTML content cannot contain inline event handlers (onclick, onload, etc.)");
        attr.GetValidationResult("<a href=\"javascript:alert(1)\">Link</a>", ctx)!.ErrorMessage
            .Should().Be("HTML content cannot contain javascript: protocol in attributes");
        attr.GetValidationResult("plain text without tags", ctx)!.ErrorMessage
            .Should().Be("Content must contain valid HTML tags");

        attr.GetValidationResult("<p>Hello <strong>InboxHero</strong></p>", ctx)
            .Should().Be(ValidationResult.Success);
    }

    [Theory]
    [InlineData("Cannot insert duplicate key row", typeof(ConflictException), "A record with this value already exists.")]
    [InlineData("Violation of UNIQUE KEY constraint", typeof(ConflictException), "A record with this value already exists.")]
    [InlineData("Error 2627 occurred", typeof(ConflictException), "A record with this value already exists.")]
    [InlineData("Error 2601 occurred", typeof(ConflictException), "A record with this value already exists.")]
    [InlineData("The DELETE statement conflicted with the FOREIGN KEY constraint", typeof(BadRequestException), "The operation violates referential integrity constraints.")]
    [InlineData("Error 547 occurred", typeof(BadRequestException), "The operation violates referential integrity constraints.")]
    [InlineData("Cosmos Conflict while updating item", typeof(ConflictException), "A conflict occurred while saving the data.")]
    [InlineData("HTTP 409 returned", typeof(ConflictException), "A conflict occurred while saving the data.")]
    [InlineData("Unknown database failure", typeof(BadRequestException), "An error occurred while saving the data.")]
    public void DbExceptionHelper_HandleDbUpdateException_MapsInnerMessagesCorrectly(
        string innerMessage,
        Type expectedExceptionType,
        string expectedMessage)
    {
        var dbEx = new DbUpdateException("Save failed", new InvalidOperationException(innerMessage));

        var mapped = DbExceptionHelper.HandleDbUpdateException(dbEx);

        mapped.Should().BeOfType(expectedExceptionType);
        mapped.Message.Should().Be(expectedMessage);
        mapped.InnerException.Should().BeSameAs(dbEx);
    }

    [Fact]
    public void DbExceptionHelper_HandleDbUpdateException_MapsConcurrencyAndNullInner()
    {
        var concurrencyEx = new DbUpdateConcurrencyException("Concurrency error");
        var mappedConcurrency = DbExceptionHelper.HandleDbUpdateException(concurrencyEx);
        mappedConcurrency.Should().BeOfType<ConflictException>();
        mappedConcurrency.Message.Should().Contain("modified by another user");

        var plainDbEx = new DbUpdateException("Generic error");
        var mappedPlain = DbExceptionHelper.HandleDbUpdateException(plainDbEx);
        mappedPlain.Should().BeOfType<BadRequestException>();
        mappedPlain.Message.Should().Be("An error occurred while saving the data.");
    }

    [Fact]
    public async Task DbExceptionHelper_ExecuteSafelyAsync_ReturnsResultOrConvertsDbUpdateException()
    {
        var value = await DbExceptionHelper.ExecuteSafelyAsync(() => Task.FromResult(42));
        value.Should().Be(42);

        var voidCompleted = false;
        await DbExceptionHelper.ExecuteSafelyAsync(() =>
        {
            voidCompleted = true;
            return Task.CompletedTask;
        });
        voidCompleted.Should().BeTrue();

        var actGeneric = () => DbExceptionHelper.ExecuteSafelyAsync<int>(
            () => throw new DbUpdateException("dup", new InvalidOperationException("2627")));
        await actGeneric.Should().ThrowAsync<ConflictException>();

        var actVoid = () => DbExceptionHelper.ExecuteSafelyAsync(
            () => throw new DbUpdateException("fk", new InvalidOperationException("547")));
        await actVoid.Should().ThrowAsync<BadRequestException>();
    }

    [Theory]
    [InlineData("Development")]
    [InlineData("Production")]
    public async Task RegisterEndpointExtensions_AddAndMapEndpoints_RegistersConcreteEndpointsUnderApiGroup(string environmentName)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = environmentName
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddEndpoints(typeof(SampleEndpoint));

        await using var app = builder.Build();
        app.MapEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        var response = await client.GetAsync("/api/test-ping", TestContext.Current.CancellationToken);
        var body = await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        body.Should().Be("pong");
    }

    [Fact]
    public void OutboxEventTypeResolver_RegisterAndRegisterFromAssembly_ResolveValidEventsAndRejectInvalid()
    {
        var resolver = new OutboxEventTypeResolver();

        var invalidAct = () => resolver.Register<string>();
        invalidAct.Should().Throw<InvalidOperationException>()
            .WithMessage("*IRequest or INotification*");

        resolver.Register<SampleNotificationEvent>();
        resolver.TryResolve(nameof(SampleNotificationEvent), out var resolvedNotification).Should().BeTrue();
        resolvedNotification.Should().Be(typeof(SampleNotificationEvent));

        resolver.RegisterFromAssembly(typeof(ValidationAndHelpersTests).Assembly);
        resolver.TryResolve(nameof(SampleDomainNotification), out var resolvedDomainEvent).Should().BeTrue();
        resolvedDomainEvent.Should().Be(typeof(SampleDomainNotification));

        resolver.TryResolve(nameof(AbstractSampleDomainEvent), out var abstractType).Should().BeFalse();
        abstractType.Should().BeNull();

        resolver.TryResolve("DoesNotExist", out var missingType).Should().BeFalse();
        missingType.Should().BeNull();
    }

    [Fact]
    public void IdempotencyStore_TracksAndEvictsExpiredEntriesWhenIntervalElapses()
    {
        var store = new IdempotencyStore(TimeSpan.FromSeconds(5));

        store.HasBeenProcessed("msg-1").Should().BeFalse();
        store.MarkProcessed("msg-1");
        store.HasBeenProcessed("msg-1").Should().BeTrue();

        // Advance last eviction timestamp back 2 minutes and mark entry as expired to exercise eviction path deterministically.
        LastEvictionField(store) = DateTime.UtcNow.AddMinutes(-2);
        ProcessedMapField(store)["msg-1"] = DateTime.UtcNow.AddMinutes(-1);
        store.MarkProcessed("msg-fresh");

        store.HasBeenProcessed("msg-1").Should().BeFalse();
        store.HasBeenProcessed("msg-fresh").Should().BeTrue();
    }

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_lastEviction")]
    private static extern ref DateTime LastEvictionField(IdempotencyStore store);

    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_processed")]
    private static extern ref System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> ProcessedMapField(IdempotencyStore store);

    private sealed record SampleNotificationEvent : INotification;

    private abstract record AbstractSampleDomainEvent : DomainEvent, INotification;

    private sealed record SampleDomainNotification : DomainEvent, INotification;

    public sealed class SampleEndpoint : IEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app) =>
            app.MapGet("/test-ping", () => Results.Text("pong"));
    }

    public abstract class AbstractSampleEndpoint : IEndpoint
    {
        public abstract void MapEndpoint(IEndpointRouteBuilder app);
    }
}
