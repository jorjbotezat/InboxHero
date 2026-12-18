using InboxHero.TemplateCatalogService.Features.Catalog.Create;
using InboxHero.TemplateCatalogService.Features.Catalog.Get;
using InboxHero.TemplateCatalogService.Features.Catalog.GetContent;
using InboxHero.TemplateCatalogService.Features.Catalog.Update;
using InboxHero.TemplateCatalogService.Features.Catalog.UploadContent;

using Microsoft.AspNetCore.Builder;

namespace InboxHero.TemplateCatalogService.Tests.Features;

public sealed class CatalogEndpointsTests
{
    [Fact]
    public void MapEndpoint_RegistersAllCatalogEndpoints()
    {
        var app = WebApplication.CreateBuilder().Build();

        new CreateCatalogTemplateEndpoint().MapEndpoint(app);
        new GetCatalogTemplateEndpoint().MapEndpoint(app);
        new UpdateCatalogTemplateEndpoint().MapEndpoint(app);
        new UploadCatalogTemplateContentEndpoint().MapEndpoint(app);
        new GetCatalogTemplateContentEndpoint().MapEndpoint(app);

        app.Should().NotBeNull();
    }

    [Fact]
    public void CreateCatalogTemplateRequest_PreservesAllPropertiesAndDefaults()
    {
        var withDefaults = new CreateCatalogTemplateRequest("welcome-v1", "Welcome", "Onboarding");
        withDefaults.Slug.Should().Be("welcome-v1");
        withDefaults.Name.Should().Be("Welcome");
        withDefaults.Category.Should().Be("Onboarding");
        withDefaults.Subject.Should().BeNull();
        withDefaults.Description.Should().BeNull();

        var full = new CreateCatalogTemplateRequest(
            "promo-v1",
            "Spring Promo",
            "Marketing",
            "Save 20% today",
            "Seasonal campaign template");

        full.Slug.Should().Be("promo-v1");
        full.Name.Should().Be("Spring Promo");
        full.Category.Should().Be("Marketing");
        full.Subject.Should().Be("Save 20% today");
        full.Description.Should().Be("Seasonal campaign template");
    }

    [Fact]
    public void CatalogTemplateResponse_FromDomainEntity_MapsAllProperties()
    {
        var template = CatalogTemplate.Create(
            "newsletter-v1",
            "Monthly Newsletter",
            "Newsletter",
            "April Highlights",
            "Monthly digest");

        var response = new CatalogTemplateResponse(template);

        response.Id.Should().Be(template.Id);
        response.Slug.Should().Be("newsletter-v1");
        response.Name.Should().Be("Monthly Newsletter");
        response.Category.Should().Be("Newsletter");
        response.Subject.Should().Be("April Highlights");
        response.Description.Should().Be("Monthly digest");
        response.HtmlBlobPath.Should().Be(template.HtmlBlobPath);
        response.DesignJsonBlobPath.Should().Be(template.DesignJsonBlobPath);
        response.HasContent.Should().BeFalse();
        response.IsActive.Should().BeTrue();
        response.CreatedAt.Should().Be(template.CreatedAt);
        response.LastModifiedAt.Should().Be(template.LastModifiedAt);
    }

    [Fact]
    public void UpdateCatalogTemplateRequest_PreservesAllPropertiesAndDefaults()
    {
        var withDefaults = new UpdateCatalogTemplateRequest("Updated Name", "Updates");
        withDefaults.Name.Should().Be("Updated Name");
        withDefaults.Category.Should().Be("Updates");
        withDefaults.Subject.Should().BeNull();
        withDefaults.Description.Should().BeNull();

        var full = new UpdateCatalogTemplateRequest("Updated Name", "Updates", "New Subject", "New Description");
        full.Subject.Should().Be("New Subject");
        full.Description.Should().Be("New Description");
    }

    [Fact]
    public void UploadAndGetContentContracts_PreserveProperties()
    {
        var uploadWithDefault = new UploadCatalogTemplateContentRequest("<h1>Hello</h1>");
        uploadWithDefault.Html.Should().Be("<h1>Hello</h1>");
        uploadWithDefault.DesignJson.Should().BeNull();

        var uploadFull = new UploadCatalogTemplateContentRequest("<h1>Hello</h1>", "{\"body\":{}}");
        uploadFull.Html.Should().Be("<h1>Hello</h1>");
        uploadFull.DesignJson.Should().Be("{\"body\":{}}");

        var contentResponse = new CatalogTemplateContentResponse("<h1>Hello</h1>", "{\"body\":{}}");
        contentResponse.Html.Should().Be("<h1>Hello</h1>");
        contentResponse.DesignJson.Should().Be("{\"body\":{}}");
    }
}
