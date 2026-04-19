namespace InboxHero.Shared.Kernel.ValueObjects;

public readonly record struct HttpUrl
{
    public string Value { get; }
    
    public HttpUrl(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri))
        {
            throw new ArgumentException("Invalid URL format.", nameof(value));
        }

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
        {
            throw new ArgumentException("URL must use HTTP or HTTPS scheme.", nameof(value));
        }

        Value = value.Trim();
    }
    
    public override string ToString() => Value;
    
    public static implicit operator string(HttpUrl url) => url.Value;
}
