using FluentAssertions;
using InboxHero.EmailTemplateService.Domain;
using InboxHero.EmailTemplateService.Events;
using InboxHero.EmailTemplateService.Features.Templates;
using InboxHero.Shared.Exceptions;
using Xunit;

namespace InboxHero.EmailTemplateService.Tests.Domain;

public sealed class EmailTemplateTests
{
    [Fact]
    public void MarkContentUpdated_ShouldSetHasContentToTrue_AndEmitContentUpdatedDomainEvent()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Welcome Email", "Welcome!", "A greeting email");
        template.HasContent.Should().BeFalse();

        // Act
        template.MarkContentUpdated();

        // Assert
        template.HasContent.Should().BeTrue();
        template.LastModifiedAt.Should().NotBeNull();
        template.DomainEvents.Should().ContainSingle(e => e is EmailTemplateContentUpdatedDomainEvent);

        var contentUpdatedEvent = template.DomainEvents
            .OfType<EmailTemplateContentUpdatedDomainEvent>()
            .Single();
        contentUpdatedEvent.TenantId.Should().Be(tenantId);
        contentUpdatedEvent.Id.Should().Be(template.Id);
    }

    [Fact]
    public void SetThumbnail_ShouldSetThumbnailBlobPathAndLastModifiedAt_WithoutEmittingContentUpdatedDomainEvent()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Newsletter");
        var initialEventsCount = template.DomainEvents.Count;
        var thumbnailPath = EmailTemplate.BuildThumbnailBlobPath(tenantId, template.Id);

        // Act
        template.SetThumbnail(thumbnailPath);

        // Assert
        template.ThumbnailBlobPath.Should().Be(thumbnailPath);
        template.LastModifiedAt.Should().NotBeNull();
        template.DomainEvents.Count.Should().Be(initialEventsCount);
        template.DomainEvents.Should().NotContain(e => e is EmailTemplateContentUpdatedDomainEvent);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void SetThumbnail_WhenNullOrWhitespace_ShouldThrowValidationException(string? invalidPath)
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Newsletter");

        // Act
        var act = () => template.SetThumbnail(invalidPath!);

        // Assert
        act.Should().Throw<ValidationException>();
    }

    [Fact]
    public void BuildThumbnailBlobPath_ShouldFormatCorrectPath()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var templateId = Guid.NewGuid();

        // Act
        var path = EmailTemplate.BuildThumbnailBlobPath(tenantId, templateId);

        // Assert
        path.Should().Be($"{tenantId}/{templateId}/thumbnail.png");
    }

    [Fact]
    public void TemplateResponse_WhenThumbnailBlobPathIsSet_ShouldIncludeCacheBustingThumbnailUrl()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Promo", "Big Sale", "Promo email");
        var thumbnailPath = EmailTemplate.BuildThumbnailBlobPath(tenantId, template.Id);
        template.SetThumbnail(thumbnailPath);

        // Act
        var response = new TemplateResponse(template);

        // Assert
        response.ThumbnailUrl.Should().NotBeNull();
        response.ThumbnailUrl.Should().StartWith($"/images/{tenantId}/templates/{template.Id}/thumbnail?v=");
        var expectedTicks = (template.LastModifiedAt ?? template.CreatedAt).Ticks;
        response.ThumbnailUrl.Should().Be($"/images/{tenantId}/templates/{template.Id}/thumbnail?v={expectedTicks}");
    }

    [Fact]
    public void TemplateResponse_WhenThumbnailBlobPathIsNull_ShouldHaveNullThumbnailUrl()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Transactional");

        // Act
        var response = new TemplateResponse(template);

        // Assert
        response.ThumbnailUrl.Should().BeNull();
    }

    [Fact]
    public void TemplateResponse_HasContent_ShouldReflectTemplateHasContent()
    {
        // Arrange
        var tenantId = Guid.NewGuid();
        var template = EmailTemplate.CreateFromHtml(tenantId, "Transactional");
        var responseInitial = new TemplateResponse(template);
        responseInitial.HasContent.Should().BeFalse();

        // Act
        template.MarkContentUpdated();
        var responseUpdated = new TemplateResponse(template);

        // Assert
        responseUpdated.HasContent.Should().BeTrue();
    }
}
