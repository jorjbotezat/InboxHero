using InboxHero.Shared.Kernel.SeedWork;

namespace InboxHero.Shared.Kernel.ValueObjects;

public sealed class FromEmailAddress : ValueObject
{
    public string Name { get; }
    public EmailAddress Email { get; }
    
    public FromEmailAddress(string name, string email)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name.Length > 200)
        {
            throw new ArgumentException("Sender name must not exceed 200 characters.", nameof(name));
        }

        Name = name.Trim();
        Email = new EmailAddress(email);
    }
    
    protected override IEnumerable<object> GetEqualityComponents()
    {
        yield return Name;
        yield return Email;
    }
    
    public override string ToString() => $"{Name} <{Email}>";
}
