using System.Text.Json;
using FluentAssertions;
using InboxHero.TemplateCatalogService.Features.Catalog.Models;
using InboxHero.TemplateCatalogService.Features.Catalog.Validation;
using InboxHero.TemplateCatalogService.Serialization;
using Xunit;

namespace InboxHero.TemplateCatalogService.Tests;

public class SeedAssetsIntegrityTests
{
    private static string GetSeedTemplatesDirectory()
    {
        var seedDir = Path.Combine(AppContext.BaseDirectory, "SeedData", "Templates");
        if (Directory.Exists(seedDir))
        {
            return seedDir;
        }

        // Fallback for direct source inspection
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current != null && !File.Exists(Path.Combine(current.FullName, "InboxHero.sln")))
        {
            current = current.Parent;
        }

        if (current != null)
        {
            var fallback = Path.Combine(current.FullName, "src", "Services", "InboxHero.TemplateCatalogService", "SeedData", "Templates");
            if (Directory.Exists(fallback))
            {
                return fallback;
            }
        }

        throw new DirectoryNotFoundException($"Could not locate SeedData/Templates directory from {AppContext.BaseDirectory}");
    }

    [Fact]
    public void SeedDirectory_ContainsAllFiveExpectedTemplateFolders()
    {
        var seedDir = GetSeedTemplatesDirectory();
        var folders = Directory.GetDirectories(seedDir).Select(Path.GetFileName).ToList();

        folders.Should().Contain(new[]
        {
            "welcome-onboarding",
            "product-launch",
            "monthly-newsletter",
            "seasonal-promotion",
            "webinar-invitation"
        });
    }

    [Theory]
    [InlineData("welcome-onboarding")]
    [InlineData("product-launch")]
    [InlineData("monthly-newsletter")]
    [InlineData("seasonal-promotion")]
    [InlineData("webinar-invitation")]
    public void TemplateFolder_ContainsValidMetadata(string slug)
    {
        var seedDir = GetSeedTemplatesDirectory();
        var metadataPath = Path.Combine(seedDir, slug, "metadata.json");

        File.Exists(metadataPath).Should().BeTrue($"metadata.json must exist in {slug}");

        var json = File.ReadAllText(metadataPath);
        var metadata = JsonSerializer.Deserialize(json, TemplateCatalogServiceJsonContext.Default.TemplateSeedMetadata);

        metadata.Should().NotBeNull();
        metadata!.Slug.Should().Be(slug);
        metadata.Name.Should().NotBeNullOrWhiteSpace();
        metadata.Category.Should().NotBeNullOrWhiteSpace();
        metadata.Id.Should().NotBeNull();
    }

    [Theory]
    [InlineData("welcome-onboarding")]
    [InlineData("product-launch")]
    [InlineData("monthly-newsletter")]
    [InlineData("seasonal-promotion")]
    [InlineData("webinar-invitation")]
    public void TemplateFolder_ContainsValidUnlayerDesignJson(string slug)
    {
        var seedDir = GetSeedTemplatesDirectory();
        var designPath = Path.Combine(seedDir, slug, "design.json");

        File.Exists(designPath).Should().BeTrue($"design.json must exist in {slug}");

        var json = File.ReadAllText(designPath);
        using var doc = JsonDocument.Parse(json);

        doc.RootElement.ValueKind.Should().Be(JsonValueKind.Object);
        doc.RootElement.TryGetProperty("counters", out var counters).Should().BeTrue("Unlayer design must have counters");
        doc.RootElement.TryGetProperty("body", out var body).Should().BeTrue("Unlayer design must have body");
        body.TryGetProperty("rows", out var rows).Should().BeTrue("Unlayer body must have rows");
        rows.ValueKind.Should().Be(JsonValueKind.Array);
        rows.GetArrayLength().Should().BeGreaterThan(0, "Unlayer design must have at least one row");
    }

    [Theory]
    [InlineData("welcome-onboarding")]
    [InlineData("product-launch")]
    [InlineData("monthly-newsletter")]
    [InlineData("seasonal-promotion")]
    [InlineData("webinar-invitation")]
    public void TemplateFolder_ContainsValidResponsiveHtml_PassingValidationAttribute(string slug)
    {
        var seedDir = GetSeedTemplatesDirectory();
        var htmlPath = Path.Combine(seedDir, slug, "template.html");

        File.Exists(htmlPath).Should().BeTrue($"template.html must exist in {slug}");

        var html = File.ReadAllText(htmlPath);
        html.Should().NotBeNullOrWhiteSpace();

        // Must pass ValidHtmlAttribute validation rules
        var validator = new ValidHtmlAttribute();
        var validationResult = validator.GetValidationResult(html, new System.ComponentModel.DataAnnotations.ValidationContext(html));

        validationResult.Should().Be(System.ComponentModel.DataAnnotations.ValidationResult.Success,
            $"HTML for {slug} must pass ValidHtmlAttribute checks: {validationResult?.ErrorMessage}");

        html.Should().NotContain("<script", "HTML email must not contain script tags");
        html.Should().NotContain("javascript:", "HTML email must not contain javascript: URIs");
        html.Should().Contain("<table", "HTML email should use responsive table markup");
    }
}
