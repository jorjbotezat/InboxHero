using AngleSharp.Html;
using AngleSharp.Html.Parser;

namespace InboxHero.EmailSendingService.Helpers;

public static class HtmlLinkExtractor
{
    private static readonly IHtmlParser HtmlParser = new HtmlParser();
    private static readonly HtmlMarkupFormatter HtmlMarkupFormatter = new();

    public static (string Html, IReadOnlyList<ExtractedLink> ExtractedLinks) ExtractAndReplace(string html)
    {
        var document = HtmlParser.ParseDocument(html);
        var anchors = document.QuerySelectorAll("a[href]");
        var urlToLink = new Dictionary<string, ExtractedLink>(StringComparer.OrdinalIgnoreCase);

        foreach (var anchor in anchors)
        {
            var href = anchor.GetAttribute("href");
            if (!IsTrackable(href))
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
        document.ToHtml(writer, HtmlMarkupFormatter);
        return (writer.ToString(), [.. urlToLink.Values]);
    }

    private static bool IsTrackable(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
        {
            return false;
        }

        return !href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase)
            && !href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase)
            && !href.StartsWith("#", StringComparison.OrdinalIgnoreCase);
    }
}
