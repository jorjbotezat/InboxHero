using FluentAssertions;
using InboxHero.TemplateCatalogService.Domain;
using ValidationException = InboxHero.Shared.Exceptions.ValidationException;
using Xunit;

namespace InboxHero.TemplateCatalogService.Tests;

public class CatalogTemplateTests
{
    [Fact]
    public void Create_WithValidParameters_InitializesPropertiesAndBlobPaths()
    {
        // Arrange
        var slug = "welcome-email";
        var name = "Welcome Email";
        var category = "Onboarding";
        var subject = "Welcome to InboxHero";
        var description = "Starter onboarding template";
        var id = Guid.NewGuid();

        // Act
        var template = CatalogTemplate.Create(slug, name, category, subject, description, id);

        // Assert
        template.Id.Should().Be(id);
        template.Slug.Should().Be(slug);
        template.Name.Should().Be(name);
        template.Category.Should().Be(category);
        template.Subject.Should().Be(subject);
        template.Description.Should().Be(description);
        template.HtmlBlobPath.Should().Be($"catalog/{id}/template.html");
        template.DesignJsonBlobPath.Should().Be($"catalog/{id}/template.json");
        template.HasContent.Should().BeFalse();
        template.IsActive.Should().BeTrue();
    }

    [Fact]
    public void Create_WithUnnormalizedSlug_NormalizesSlug()
    {
        // Arrange
        var rawSlug = "  Welcome -- Email!! 2026  ";

        // Act
        var template = CatalogTemplate.Create(rawSlug, "Welcome", "Onboarding");

        // Assert
        template.Slug.Should().Be("welcome-email-2026");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithEmptySlug_ThrowsValidationException(string? invalidSlug)
    {
        // Act
        var act = () => CatalogTemplate.Create(invalidSlug!, "Valid Name", "Onboarding");

        // Assert
        act.Should().Throw<ValidationException>()
            .Where(ex => ex.Errors.ContainsKey("Slug"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithEmptyName_ThrowsValidationException(string? invalidName)
    {
        // Act
        var act = () => CatalogTemplate.Create("valid-slug", invalidName!, "Onboarding");

        // Assert
        act.Should().Throw<ValidationException>()
            .Where(ex => ex.Errors.ContainsKey("Name"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_WithEmptyCategory_ThrowsValidationException(string? invalidCategory)
    {
        // Act
        var act = () => CatalogTemplate.Create("valid-slug", "Valid Name", invalidCategory!);

        // Assert
        act.Should().Throw<ValidationException>()
            .Where(ex => ex.Errors.ContainsKey("Category"));
    }

    [Fact]
    public void UpdateMetadata_UpdatesFieldsAndLastModifiedAt()
    {
        // Arrange
        var template = CatalogTemplate.Create("initial-slug", "Initial Name", "Onboarding");
        var originalModified = template.LastModifiedAt;

        // Act
        template.UpdateMetadata("Updated Name", "Product", "New Subject", "New Description");

        // Assert
        template.Name.Should().Be("Updated Name");
        template.Category.Should().Be("Product");
        template.Subject.Should().Be("New Subject");
        template.Description.Should().Be("New Description");
        template.LastModifiedAt.Should().NotBeNull();
        template.LastModifiedAt.Should().NotBe(originalModified);
    }

    [Fact]
    public void MarkContentUpdated_SetsHasContentAndLastModifiedAt()
    {
        // Arrange
        var template = CatalogTemplate.Create("initial-slug", "Initial Name", "Onboarding");

        // Act
        template.MarkContentUpdated();

        // Assert
        template.HasContent.Should().BeTrue();
        template.LastModifiedAt.Should().NotBeNull();
    }
}
