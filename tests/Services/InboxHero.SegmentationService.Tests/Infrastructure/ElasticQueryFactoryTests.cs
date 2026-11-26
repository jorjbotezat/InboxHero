using System.Text.Json;
using Elastic.Clients.Elasticsearch;
using Elastic.Clients.Elasticsearch.QueryDsl;
using FluentAssertions;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Infrastructure;
using InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;
using InboxHero.Shared.Aspire;
using Xunit;

namespace InboxHero.SegmentationService.Tests.Infrastructure;

public sealed class ElasticQueryFactoryTests
{
    [Fact]
    public void EqualsQueryStrategy_ShouldAppendKeyword_OnlyForStringFields()
    {
        var strategy = new EqualsQueryStrategy();

        var stringQuery = strategy.BuildQuery("customFields.string.industry", "FinTech").Term;
        stringQuery.Should().NotBeNull();
        stringQuery!.Field.ToString().Should().Be("customFields.string.industry.keyword");

        var numberQuery = strategy.BuildQuery("customFields.number.lead_score", "85").Term;
        numberQuery.Should().NotBeNull();
        numberQuery!.Field.ToString().Should().Be("customFields.number.lead_score");

        var boolQuery = strategy.BuildQuery("customFields.boolean.is_vip", "true").Term;
        boolQuery.Should().NotBeNull();
        boolQuery!.Field.ToString().Should().Be("customFields.boolean.is_vip");

        var dateQuery = strategy.BuildQuery("customFields.date.signup_date", "2026-05-01T00:00:00Z").Term;
        dateQuery.Should().NotBeNull();
        dateQuery!.Field.ToString().Should().Be("customFields.date.signup_date");
    }

    [Fact]
    public void NotEqualsQueryStrategy_ShouldAppendKeywordForStringFieldsInsideMustNot()
    {
        var strategy = new NotEqualsQueryStrategy();

        var boolQuery = strategy.BuildQuery("company", "Acme").Bool;
        boolQuery.Should().NotBeNull();
        var innerTerm = boolQuery!.MustNot!.Single().Term;
        innerTerm.Should().NotBeNull();
        innerTerm!.Field.ToString().Should().Be("company.keyword");
    }

    [Fact]
    public void GreaterThanAndLessThanStrategies_ShouldEmitNumberRangeForNumbers_AndDateRangeForDates()
    {
        var gtStrategy = new GreaterThanQueryStrategy();
        var ltStrategy = new LessThanQueryStrategy();

        var numRange = gtStrategy.BuildQuery("customFields.number.lead_score", "50").Range as NumberRangeQuery;
        numRange.Should().NotBeNull();
        numRange!.Field.ToString().Should().Be("customFields.number.lead_score");
        numRange.Gt.Should().NotBeNull();

        var dateRange = ltStrategy.BuildQuery("customFields.date.renewal_date", "2026-12-31T00:00:00Z").Range as DateRangeQuery;
        dateRange.Should().NotBeNull();
        dateRange!.Field.ToString().Should().Be("customFields.date.renewal_date");
        dateRange.Lt.Should().NotBeNull();
    }

    [Fact]
    public void HasOpenedCampaignQueryStrategy_ShouldNormalizeCampaignIdAndLookupOpenerIds()
    {
        var campaignId = Guid.NewGuid();
        var strategy = new HasOpenedCampaignQueryStrategy();

        var query = strategy.BuildQuery("campaignEngagement", campaignId.ToString("D"));

        using var doc = SerializeQuery(query);
        AssertTermsLookup(doc.RootElement, campaignId.ToString("N"), "openerIds");
    }

    [Fact]
    public void HasNotOpenedCampaignQueryStrategy_ShouldScopeToSentIdsAndExcludeOpenerIds()
    {
        var campaignId = Guid.NewGuid();
        var strategy = new HasNotOpenedCampaignQueryStrategy();

        var query = strategy.BuildQuery("campaignEngagement", campaignId.ToString("D"));

        using var doc = SerializeQuery(query);
        var boolEl = doc.RootElement.GetProperty("bool");
        AssertTermsLookup(SingleElement(boolEl.GetProperty("must")), campaignId.ToString("N"), "sentIds");
        AssertTermsLookup(SingleElement(boolEl.GetProperty("must_not")), campaignId.ToString("N"), "openerIds");
    }

    [Fact]
    public void HasClickedLinkAndHasClickedSpecificLinkQueryStrategies_ShouldLookupCampaignAndPerLinkClickers()
    {
        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var campaignClickStrategy = new HasClickedLinkQueryStrategy();
        var specificLinkClickStrategy = new HasClickedSpecificLinkQueryStrategy();

        using var campaignDoc = SerializeQuery(campaignClickStrategy.BuildQuery("campaignEngagement", campaignId.ToString("D")));
        AssertTermsLookup(campaignDoc.RootElement, campaignId.ToString("N"), "clickerIds");

        using var linkDoc = SerializeQuery(specificLinkClickStrategy.BuildQuery("campaignEngagement", $"{campaignId:D}:{linkId:D}"));
        AssertTermsLookup(linkDoc.RootElement, $"{campaignId:N}:{linkId:N}", "clickerIds");
    }

    [Fact]
    public void HasNotClickedLinkAndHasNotClickedSpecificLinkQueryStrategies_ShouldScopeToSentIdsAndExcludeClickers()
    {
        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        var campaignNotClickStrategy = new HasNotClickedLinkQueryStrategy();
        var specificLinkNotClickStrategy = new HasNotClickedSpecificLinkQueryStrategy();

        using var campaignDoc = SerializeQuery(campaignNotClickStrategy.BuildQuery("campaignEngagement", campaignId.ToString("D")));
        var campaignBool = campaignDoc.RootElement.GetProperty("bool");
        AssertTermsLookup(SingleElement(campaignBool.GetProperty("must")), campaignId.ToString("N"), "sentIds");
        AssertTermsLookup(SingleElement(campaignBool.GetProperty("must_not")), campaignId.ToString("N"), "clickerIds");

        using var linkDoc = SerializeQuery(specificLinkNotClickStrategy.BuildQuery("campaignEngagement", $"{campaignId:D}:{linkId:D}"));
        var linkBool = linkDoc.RootElement.GetProperty("bool");
        AssertTermsLookup(SingleElement(linkBool.GetProperty("must")), campaignId.ToString("N"), "sentIds");
        AssertTermsLookup(SingleElement(linkBool.GetProperty("must_not")), $"{campaignId:N}:{linkId:N}", "clickerIds");
    }

    [Fact]
    public void HasFailedCampaignDeliveryQueryStrategy_ShouldNormalizeCampaignIdAndLookupFailedIds()
    {
        var campaignId = Guid.NewGuid();
        var strategy = new HasFailedCampaignDeliveryQueryStrategy();

        using var doc = SerializeQuery(strategy.BuildQuery("campaignEngagement", campaignId.ToString("D")));
        AssertTermsLookup(doc.RootElement, campaignId.ToString("N"), "failedIds");
    }

    [Fact]
    public void ElasticQueryFactory_ShouldResolveAllEngagementStrategiesInCompoundCriteria()
    {
        var resolver = new CriteriaQueryStrategyResolver(
        [
            new HasOpenedCampaignQueryStrategy(),
            new HasNotOpenedCampaignQueryStrategy(),
            new HasClickedLinkQueryStrategy(),
            new HasNotClickedLinkQueryStrategy(),
            new HasFailedCampaignDeliveryQueryStrategy()
        ]);
        var factory = new ElasticQueryFactory(resolver);
        var campaignId = Guid.NewGuid();
        var criteria = new Criteria(
            segmentOperation: SegmentOperation.And,
            subCriteria:
            [
                new Criteria("campaignEngagement", campaignId.ToString("D"), CriteriaOperation.HasOpenedCampaign),
                new Criteria("campaignEngagement", campaignId.ToString("D"), CriteriaOperation.HasNotClickedLink),
                new Criteria("campaignEngagement", campaignId.ToString("D"), CriteriaOperation.HasFailedCampaignDelivery)
            ]);

        var query = factory.BuildQuery(criteria, Guid.NewGuid());

        using var doc = SerializeQuery(query);
        var compoundMust = doc.RootElement
            .GetProperty("bool")
            .GetProperty("must")
            .EnumerateArray()
            .Last()
            .GetProperty("bool")
            .GetProperty("must")
            .EnumerateArray()
            .ToList();

        compoundMust.Should().HaveCount(3);
        AssertTermsLookup(compoundMust[0], campaignId.ToString("N"), "openerIds");
        var notClickedBool = compoundMust[1].GetProperty("bool");
        AssertTermsLookup(SingleElement(notClickedBool.GetProperty("must")), campaignId.ToString("N"), "sentIds");
        AssertTermsLookup(SingleElement(notClickedBool.GetProperty("must_not")), campaignId.ToString("N"), "clickerIds");
        AssertTermsLookup(compoundMust[2], campaignId.ToString("N"), "failedIds");
    }

    private static JsonElement SingleElement(JsonElement element) =>
        element.ValueKind == JsonValueKind.Array ? element.EnumerateArray().Single() : element;

    private static JsonDocument SerializeQuery(Query query)
    {
        var client = new ElasticsearchClient(new Uri("http://localhost:9200"));
        using var stream = new MemoryStream();
        client.RequestResponseSerializer.Serialize(query, stream);
        stream.Position = 0;
        return JsonDocument.Parse(stream);
    }

    private static void AssertTermsLookup(JsonElement queryElement, string expectedDocId, string expectedPath)
    {
        var idLookup = queryElement.GetProperty("terms").GetProperty("id");
        idLookup.GetProperty("index").GetString().Should().Be(ResourceNames.ElasticsearchIndex.CampaignEngagements);
        idLookup.GetProperty("id").GetString().Should().Be(expectedDocId);
        idLookup.GetProperty("path").GetString().Should().Be(expectedPath);
    }
}
