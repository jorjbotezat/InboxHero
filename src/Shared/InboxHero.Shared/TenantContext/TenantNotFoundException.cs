namespace InboxHero.Shared.TenantContext;

/// <summary>
/// Exception thrown when tenant ID is missing or invalid
/// </summary>
public sealed class TenantNotFoundException : Exception
{
    public TenantNotFoundException() 
        : base("Tenant ID is missing or invalid in the request")
    {
    }

    public TenantNotFoundException(string message) 
        : base(message)
    {
    }

    public TenantNotFoundException(string message, Exception innerException) 
        : base(message, innerException)
    {
    }
}
