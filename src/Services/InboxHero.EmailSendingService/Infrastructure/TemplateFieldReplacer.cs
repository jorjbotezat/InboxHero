using Fluid;

using InboxHero.Shared.Contracts.Campaigns;
using InboxHero.Shared.Contracts.Contacts;

using Microsoft.Extensions.Configuration;

using System.Text.RegularExpressions;

namespace InboxHero.EmailSendingService.Infrastructure;

public sealed partial class TemplateFieldReplacer
{
    // FluidParser is immutable and thread-safe — one instance shared across all renders.
    private static readonly FluidParser _parser = new();

    private readonly string _trackingBaseUrl;
    private readonly TrackingUrlSigner _signer;

    public TemplateFieldReplacer(IConfiguration configuration, TrackingUrlSigner signer)
    {
        _trackingBaseUrl = configuration["TrackingBaseUrl"]
            ?? throw new InvalidOperationException(
                "TrackingBaseUrl configuration is required for email template rendering.");
        _signer = signer;
    }

    /// <summary>
    /// Parses the Fluid/Liquid template AST from the link-rewritten HTML stored in Redis.
    /// Call ONCE per campaign — the returned <see cref="IFluidTemplate"/> is immutable and
    /// thread-safe; pass it to every <c>SendEmail</c> message for this campaign.
    /// </summary>
    public IFluidTemplate ParseTemplate(string html)
    {
        // Reject templates containing executable HTML before Fluid parsing.
        // The template originates from CampaignService/Redis, but defence-in-depth ensures
        // a compromised template store cannot inject scripts into outgoing emails.
        if (html.Contains("<script", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Template contains forbidden HTML pattern '<script'. " +
                "Templates must not include script tags.");

        if (html.Contains("javascript:", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "Template contains forbidden HTML pattern 'javascript:'. " +
                "Templates must not include javascript: URIs.");

        // Match inline event-handler attributes (onclick=, onload=, onerror=, etc.).
        // Uses a regex rather than " on" substring to avoid false positives on
        // normal prose such as "Click on the link" or attribute values containing "on".
        if (InlineEventHandlerPattern().IsMatch(html))
            throw new InvalidOperationException(
                "Template contains an inline event-handler attribute (e.g. onclick=, onload=). " +
                "Templates must not include inline event handlers.");

        if (!_parser.TryParse(html, out var template, out var error))
            throw new InvalidOperationException($"Failed to parse email template: {error}");

        return template;
    }

    // Matches HTML inline event-handler attributes: whitespace + "on" + letters + "=" (e.g. onclick=, onload=)
    [GeneratedRegex(@"\bon[a-z]+\s*=", RegexOptions.IgnoreCase)]
    private static partial Regex InlineEventHandlerPattern();

    /// <summary>
    /// Renders the pre-parsed template for a single contact.
    /// Creates a new <see cref="TemplateContext"/> per call — TemplateContext is NOT thread-safe.
    /// Appends a 1×1 open-tracking pixel before &lt;/body&gt;.
    /// </summary>
    public string Render(
        IFluidTemplate template,
        ContactSearchDocument contact,
        Guid campaignId,
        IReadOnlyList<ExtractedLink> links)
    {
        // TemplateContext must be created per render — not thread-safe.
        var context = new TemplateContext();

        // Contact merge fields — Fluid auto-encodes HTML by default; do NOT disable.
        context.SetValue("FirstName", contact.FirstName ?? string.Empty);
        context.SetValue("LastName", contact.LastName ?? string.Empty);
        context.SetValue("Email", contact.Email ?? string.Empty);
        context.SetValue("ContactId", contact.Id.ToString());

        // Link tracking placeholders inserted by HtmlLinkExtractor: {{link_0}}, {{link_1}}, …
        foreach (var link in links)
        {
            var sig = _signer.ComputeClickSignature(link.LinkId, campaignId, contact.Id);
            var trackingUrl = $"{_trackingBaseUrl}/api/t/c/{link.LinkId}?cid={campaignId}&ctid={contact.Id}&sig={sig}";
            context.SetValue($"link_{link.Position}", trackingUrl);
        }

        var html = template.Render(context);

        // Append open-tracking pixel before </body>; fall back to appending at end.
        var openSig = _signer.ComputeOpenSignature(campaignId, contact.Id);
        var pixel = $"""<img src="{_trackingBaseUrl}/api/t/o/{campaignId}/{contact.Id}?sig={openSig}" width="1" height="1" alt="" style="display:none" />""";
        var idx = html.IndexOf("</body>", StringComparison.OrdinalIgnoreCase);
        return idx >= 0
            ? string.Concat(html.AsSpan(0, idx), pixel, html.AsSpan(idx))
            : string.Concat(html, pixel);
    }
}
