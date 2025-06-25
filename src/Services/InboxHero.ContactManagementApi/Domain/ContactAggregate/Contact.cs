namespace InboxHero.ContactManagement.Domain.ContactAggregate
{
    public class Contact(Guid id, Guid tenantId, EmailAddress email, string? firstName, string? lastName)
    {
        public Guid Id { get; private set; } = id;
        public Guid TenantId { get; private set; } = tenantId;
        public EmailAddress Email { get; private set; } = email ?? throw new ArgumentNullException(nameof(email));
        public string? FirstName { get; private set; } = firstName;
        public string? LastName { get; private set; } = lastName;
        public DateTime CreatedAt { get; private set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; private set; } = DateTime.UtcNow;

        public void UpdateDetails(string? firstName, string? lastName)
        {
            FirstName = firstName;
            LastName = lastName;
            UpdatedAt = DateTime.UtcNow;
        }
    }
}
