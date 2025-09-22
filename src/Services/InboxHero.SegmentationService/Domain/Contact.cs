namespace InboxHero.SegmentationService.Domain;

public class Contact
{
    public Guid TenantId { get; set; }
    public Guid Id { get; set; }
    public string Email { get; set; } = default!;
    public string? FirstName { get; set; }
    public string? LastName { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? LastModifiedAt { get; set; }
}
