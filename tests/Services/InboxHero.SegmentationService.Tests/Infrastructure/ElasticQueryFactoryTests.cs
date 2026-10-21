using Elastic.Clients.Elasticsearch.QueryDsl;
using FluentAssertions;
using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Infrastructure.Elasticsearch.Strategies;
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
}
