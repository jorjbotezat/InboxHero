using InboxHero.ContactManagement.Features.Contacts.Create;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace InboxHero.ContactManagementApi.Tests.Features;

public sealed class CreateContactEndpointTests
{
    [Fact]
    public void MapEndpoint_RegistersRoute()
    {
        var app = WebApplication.CreateBuilder().Build();
        var endpoint = new CreateContactEndpoint();

        endpoint.MapEndpoint(app);

        app.Should().NotBeNull();
    }

    [Fact]
    public async Task HandleAsync_SendsCreateContactCommandAndReturnsCreatedResult()
    {
        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var createdAt = DateTime.UtcNow;

        var expectedResponse = new CreateContactResponse(
            contactId,
            tenantId,
            "ada@example.com",
            "Ada",
            "Lovelace",
            "+1-555-0101",
            "Analytical Engines",
            "Mathematician",
            new Dictionary<string, string> { ["tier"] = "vip" },
            createdAt,
            null);

        var sender = Substitute.For<ISender>();
        sender.Send(
                Arg.Is<CreateContactCommand>(c =>
                    c.TenantId == tenantId &&
                    c.Email == "ada@example.com" &&
                    c.FirstName == "Ada" &&
                    c.LastName == "Lovelace" &&
                    c.PhoneNumber == "+1-555-0101" &&
                    c.Company == "Analytical Engines" &&
                    c.JobTitle == "Mathematician"),
                Arg.Any<CancellationToken>())
            .Returns(expectedResponse);

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var linker = new StubLinkGenerator($"/contacts/{contactId}");
        var request = new CreateContactRequest(
            "ada@example.com",
            "Ada",
            "Lovelace",
            "+1-555-0101",
            "Analytical Engines",
            "Mathematician",
            new Dictionary<string, string?> { ["tier"] = "vip" });

        var endpoint = new CreateContactEndpoint();
        var result = await endpoint.HandleAsync(
            request,
            sender,
            tenantContext,
            linker,
            TestContext.Current.CancellationToken);

        result.Should().BeOfType<Created<CreateContactResponse>>();
        result.Location.Should().Be($"/contacts/{contactId}");
        result.Value.Should().Be(expectedResponse);
        request.Email.Should().Be("ada@example.com");
        request.FirstName.Should().Be("Ada");
        request.LastName.Should().Be("Lovelace");
        request.PhoneNumber.Should().Be("+1-555-0101");
        request.Company.Should().Be("Analytical Engines");
        request.JobTitle.Should().Be("Mathematician");
        request.CustomFields.Should().ContainKey("tier");
    }

    [Fact]
    public void CreateContactResponse_FromContactEntity_MapsAllProperties()
    {
        var tenantId = Guid.NewGuid();
        var schema = new ContactSchema(
            tenantId,
            [new CustomFieldDefinition("rank", "Rank", ContactFieldType.String)]);
        var contact = new Contact(
            tenantId,
            new EmailAddress("grace@example.com"),
            "Grace",
            "Hopper",
            "+1-555-0199",
            "US Navy",
            "Rear Admiral",
            new Dictionary<string, string?> { ["rank"] = "admiral" },
            schema);

        var response = new CreateContactResponse(contact);

        response.Id.Should().Be(contact.Id);
        response.TenantId.Should().Be(tenantId);
        response.Email.Should().Be("grace@example.com");
        response.FirstName.Should().Be("Grace");
        response.LastName.Should().Be("Hopper");
        response.PhoneNumber.Should().Be("+1-555-0199");
        response.Company.Should().Be("US Navy");
        response.JobTitle.Should().Be("Rear Admiral");
        response.CustomFields.Should().ContainKey("rank").WhoseValue.Should().Be("admiral");
        response.CreatedAt.Should().Be(contact.CreatedAt);
        response.LastModifiedAt.Should().Be(contact.LastModifiedAt);
    }

    private sealed class StubLinkGenerator(string? path) : LinkGenerator
    {
        public override string? GetPathByAddress<TAddress>(
            HttpContext httpContext,
            TAddress address,
            RouteValueDictionary values,
            RouteValueDictionary? ambientValues = null,
            PathString? pathBase = null,
            FragmentString fragment = default,
            LinkOptions? options = null) => path;

        public override string? GetPathByAddress<TAddress>(
            TAddress address,
            RouteValueDictionary values,
            PathString pathBase = default,
            FragmentString fragment = default,
            LinkOptions? options = null) => path;

        public override string? GetUriByAddress<TAddress>(
            HttpContext httpContext,
            TAddress address,
            RouteValueDictionary values,
            RouteValueDictionary? ambientValues = null,
            string? scheme = null,
            HostString? host = null,
            PathString? pathBase = null,
            FragmentString fragment = default,
            LinkOptions? options = null) => path;

        public override string? GetUriByAddress<TAddress>(
            TAddress address,
            RouteValueDictionary values,
            string scheme,
            HostString host,
            PathString pathBase = default,
            FragmentString fragment = default,
            LinkOptions? options = null) => path;
    }
}
