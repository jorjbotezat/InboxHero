using AngleSharp.Html;
using AngleSharp.Html.Parser;

namespace InboxHero.CampaignService.Helpers;

public static class HtmlLinkExtractor
{
    private static readonly IHtmlParser _htmlParser = new HtmlParser();
    private static readonly HtmlMarkupFormatter _htmlMarkupFormatter = new();

    public static (string Html, IReadOnlyList<ExtractedLink> extractedLinks) ExtractAndReplace(string html)
    {
        var document = _htmlParser.ParseDocument(html);
        var anchorElements = document.QuerySelectorAll("a[href]");

        var urlToLink = new Dictionary<string, ExtractedLink>(StringComparer.OrdinalIgnoreCase);

        foreach (var anchor in anchorElements)
        {
            var href = anchor.GetAttribute("href");
            if (!IsValidLink(href))
            {
                continue;
            }

            if (!urlToLink.TryGetValue(href!, out var extractedLink))
            {
                extractedLink = new ExtractedLink(Guid.CreateVersion7(), href!, urlToLink.Count);
                urlToLink[href!] = extractedLink;
            }

            anchor.SetAttribute("href", $"{{{{link_{extractedLink.Position}}}}}");
        }

        using var writer = new StringWriter();
        document.ToHtml(writer, _htmlMarkupFormatter);
        var modifiedHtml = writer.ToString();

        return (modifiedHtml, [.. urlToLink.Values]);
    }

    private static bool IsValidLink(string? href)
    {
        var isNullOrWhiteSpace = string.IsNullOrWhiteSpace(href);
        var startsWithMailto = href is not null && href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase);
        var startsWithTel = href is not null && href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase);
        var startsWithHash = href is not null && href.StartsWith("#", StringComparison.OrdinalIgnoreCase);

        return !isNullOrWhiteSpace &&
            !startsWithMailto &&
            !startsWithTel &&
            !startsWithHash;
    }
}

public sealed record ExtractedLink(
    Guid LinkId,
    string OriginalUrl,
    int Position);
