using InboxHero.EmailTemplateService.Events;

using ValidationException = InboxHero.Shared.Exceptions.ValidationException;

namespace InboxHero.EmailTemplateService.Domain;

public sealed class EmailTemplate : AuditableEntity, IAggregateRoot
{
    // Required
    public string Name { get; private set; } = null!;

    // Optional
    public string? Description { get; private set; }
    public string? Subject { get; private set; }

    // Blob Storage Paths (store references, not content)
    public string HtmlBlobPath { get; private set; } = null!;
    public string? DesignJsonBlobPath { get; private set; }
    public string? ThumbnailBlobPath { get; private set; }

    // Status
    public bool HasContent { get; private set; }
    public bool IsDraft { get; private set; } = true;
    public bool IsDeleted { get; private set; }
    public DateTime? DeletedAt { get; private set; }
    public DateTime? PublishedAt { get; private set; }

    // EF Core
    private EmailTemplate() { }

    private EmailTemplate(
        Guid tenantId,
        string name,
        string? subject,
        string? description,
        bool isDraft)
    {
        if (tenantId == Guid.Empty)
        {
            throw new ValidationException("TenantId", "TenantId cannot be empty");
        }

        TenantId = tenantId;
        SetName(name);
        Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        IsDraft = isDraft;

        // Build blob paths
        HtmlBlobPath = BuildHtmlBlobPath(tenantId, Id);

        AddDomainEvent(new EmailTemplateCreatedDomainEvent(this));
    }

    // Factory: HTML-only (user-provided template)
    public static EmailTemplate CreateFromHtml(
        Guid tenantId,
        string name,
        string? subject = null,
        string? description = null,
        bool isDraft = true)
        => new(tenantId, name, subject, description, isDraft);

    // Factory: Visual editor document + rendered HTML
    public static EmailTemplate CreateVisual(
        Guid tenantId,
        string name,
        string? subject = null,
        string? description = null,
        bool isDraft = true)
    {
        var template = new EmailTemplate(tenantId, name, subject, description, isDraft);
        template.DesignJsonBlobPath = BuildDesignJsonBlobPath(tenantId, template.Id);
        return template;
    }

    // Mutations
    public void UpdateMetadata(string name, string? subject, string? description)
    {
        SetName(name);
        Subject = string.IsNullOrWhiteSpace(subject) ? null : subject.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new EmailTemplateUpdatedDomainEvent(this));
    }

    public void MarkAsHtmlOnlyTemplate()
    {
        if (DesignJsonBlobPath is not null)
        {
            DesignJsonBlobPath = null;
            LastModifiedAt = DateTime.UtcNow;
            AddDomainEvent(new EmailTemplateUpdatedDomainEvent(this));
        }
    }

    public void EnableVisualTemplate()
    {
        if (DesignJsonBlobPath is null)
        {
            DesignJsonBlobPath = BuildDesignJsonBlobPath(TenantId, Id);
            LastModifiedAt = DateTime.UtcNow;
            AddDomainEvent(new EmailTemplateUpdatedDomainEvent(this));
        }
    }

    // Add this method to support content updates
    public void MarkContentUpdated()
    {
        HasContent = true;
        LastModifiedAt = DateTime.UtcNow;
        AddDomainEvent(new EmailTemplateContentUpdatedDomainEvent(this));
    }

    public void SetThumbnail(string thumbnailBlobPath)
    {
        if (string.IsNullOrWhiteSpace(thumbnailBlobPath))
        {
            throw new ValidationException(nameof(ThumbnailBlobPath), "Thumbnail blob path cannot be empty");
        }

        ThumbnailBlobPath = thumbnailBlobPath.Trim();
        LastModifiedAt = DateTime.UtcNow;
    }

    public void Publish()
    {
        if (!IsDraft)
        {
            return;
        }

        IsDraft = false;
        PublishedAt = DateTime.UtcNow;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new EmailTemplatePublishedDomainEvent(this));
    }

    public void Unpublish()
    {
        if (IsDraft)
        {
            return;
        }

        IsDraft = true;
        PublishedAt = null;
        LastModifiedAt = DateTime.UtcNow;
    }

    public void Delete()
    {
        if (IsDeleted)
        {
            return;
        }

        IsDeleted = true;
        DeletedAt = DateTime.UtcNow;
        LastModifiedAt = DateTime.UtcNow;

        AddDomainEvent(new EmailTemplateDeletedDomainEvent(this));
    }

    public void Restore()
    {
        if (!IsDeleted)
        {
            return;
        }

        IsDeleted = false;
        DeletedAt = null;
        LastModifiedAt = DateTime.UtcNow;
    }

    // Path builders
    public static string BuildHtmlBlobPath(Guid tenantId, Guid templateId)
        => $"{tenantId}/{templateId}/template.html";

    public static string BuildDesignJsonBlobPath(Guid tenantId, Guid templateId)
        => $"{tenantId}/{templateId}/template.json";

    public static string BuildThumbnailBlobPath(Guid tenantId, Guid templateId)
        => $"{tenantId}/{templateId}/thumbnail.png";

    // Internal validation
    private void SetName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ValidationException(nameof(Name), "Template name cannot be empty");
        }

        Name = name.Trim();
    }
}
