namespace InboxHero.CampaignService.Tests.Helpers;

public sealed class HtmlLinkExtractorTests
{
    [Fact]
    public void ExtractAndReplace_ExtractsUniqueLinksAndReplacesHrefsWithPlaceholders()
    {
        const string html = """
            <html><body>
                <a href="https://example.com/offer">Offer</a>
                <a href="https://example.com/blog">Blog</a>
                <a href="HTTPS://EXAMPLE.COM/OFFER">Offer Again</a>
            </body></html>
            """;

        var (modifiedHtml, links) = HtmlLinkExtractor.ExtractAndReplace(html);

        links.Should().HaveCount(2);
        links[0].OriginalUrl.Should().Be("https://example.com/offer");
        links[0].Position.Should().Be(0);
        links[0].LinkId.Should().NotBeEmpty();
        links[1].OriginalUrl.Should().Be("https://example.com/blog");
        links[1].Position.Should().Be(1);

        modifiedHtml.Should().Contain("href=\"{{link_0}}\"");
        modifiedHtml.Should().Contain("href=\"{{link_1}}\"");
        modifiedHtml.Should().NotContain("https://example.com/offer");
        modifiedHtml.Should().NotContain("https://example.com/blog");
    }

    [Fact]
    public void ExtractAndReplace_SkipsMailtoTelAnchorAndEmptyHrefs()
    {
        const string html = """
            <html><body>
                <a href="mailto:support@example.com">Email</a>
                <a href="tel:+123456789">Call</a>
                <a href="#top">Back to top</a>
                <a href="   ">Blank</a>
                <a href="https://inboxhero.io/docs">Docs</a>
            </body></html>
            """;

        var (modifiedHtml, links) = HtmlLinkExtractor.ExtractAndReplace(html);

        links.Should().ContainSingle();
        links[0].OriginalUrl.Should().Be("https://inboxhero.io/docs");
        modifiedHtml.Should().Contain("mailto:support@example.com");
        modifiedHtml.Should().Contain("tel:+123456789");
        modifiedHtml.Should().Contain("#top");
        modifiedHtml.Should().Contain("href=\"{{link_0}}\"");
    }

    [Fact]
    public void ExtractAndReplace_NoAnchors_ReturnsEmptyList()
    {
        const string html = "<html><body><p>Hello world</p></body></html>";

        var (modifiedHtml, links) = HtmlLinkExtractor.ExtractAndReplace(html);

        links.Should().BeEmpty();
        modifiedHtml.Should().Contain("Hello world");
    }
}
