namespace InboxHero.SegmentationService.Tests.Infrastructure.AI;

public sealed class SegmentCriteriaAiValidatorTests
{
    private static readonly ResolvedCustomFieldItem[] SampleCustomFields =
    [
        new("industry", "Industry", ContactFieldType.String, "customFields.string.industry"),
        new("lead_score", "Lead Score", ContactFieldType.Number, "customFields.number.lead_score"),
        new("renewal_date", "Renewal Date", ContactFieldType.Date, "customFields.date.renewal_date"),
        new("is_vip", "VIP Customer", ContactFieldType.Boolean, "customFields.boolean.is_vip")
    ];

    [Fact]
    public void ValidateAndPrune_ValidStandardAndCustomFields_PreservesAndNormalizesCriteria()
    {
        var draft = new SegmentAiDraft(
            "VIP Tech Leads",
            "Filters VIP tech contacts.",
            null,
            new Criteria(
                segmentOperation: SegmentOperation.And,
                subCriteria:
                [
                    new Criteria("email", "@acme.com", CriteriaOperation.Contains),
                    new Criteria("createdAt", "2026-01-01T00:00:00Z", CriteriaOperation.GreaterThan),
                    new Criteria("customFields.string.industry", "Software", CriteriaOperation.Equals),
                    new Criteria("customFields.number.lead_score", "75.5", CriteriaOperation.GreaterThan),
                    new Criteria("customFields.date.renewal_date", "2026-12-31T00:00:00Z", CriteriaOperation.LessThan),
                    new Criteria("customFields.boolean.is_vip", "True", CriteriaOperation.Equals)
                ]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.FailureReason.Should().BeNull();
        result.Warnings.Should().BeEmpty();
        result.Criteria.Should().NotBeNull();
        result.Criteria.SegmentOperation.Should().Be(SegmentOperation.And);
        result.Criteria.SubCriteria.Should().HaveCount(6);
        result.Criteria.SubCriteria[5].Value.Should().Be("true");
    }

    [Fact]
    public void ValidateAndPrune_SingleLeafRoot_NormalizesIntoAndGroup()
    {
        var draft = new SegmentAiDraft(
            "Acme Employees",
            "Contacts at Acme.",
            null,
            new Criteria("company", "Acme", CriteriaOperation.Equals));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.FailureReason.Should().BeNull();
        result.Criteria.Should().NotBeNull();
        result.Criteria.IsLeaf.Should().BeFalse();
        result.Criteria.SegmentOperation.Should().Be(SegmentOperation.And);
        result.Criteria.SubCriteria.Should().ContainSingle();
        result.Criteria.SubCriteria[0].Field.Should().Be("company");
    }

    [Fact]
    public void ValidateAndPrune_HallucinatedCustomField_PrunesWithWarning()
    {
        var draft = new SegmentAiDraft(
            "Filtered Contacts",
            "Filter",
            null,
            new Criteria(
                segmentOperation: SegmentOperation.And,
                subCriteria:
                [
                    new Criteria("company", "Acme", CriteriaOperation.Equals),
                    new Criteria("customFields.string.nonexistent_field", "foo", CriteriaOperation.Equals)
                ]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.FailureReason.Should().BeNull();
        result.Criteria.Should().NotBeNull();
        result.Criteria.SubCriteria.Should().ContainSingle(c => c.Field == "company");
        result.Warnings.Should().ContainSingle(w => w.Contains("customFields.string.nonexistent_field", StringComparison.Ordinal));
    }

    [Fact]
    public void ValidateAndPrune_ValidCampaignAndLinkEngagement_NormalizesFieldAndGuidFormat()
    {
        var campaignId = Guid.NewGuid();
        var linkId = Guid.NewGuid();
        SegmentAiCandidateCampaign[] campaigns =
        [
            new(campaignId, "Spring Launch", "Spring Sale", [new ResolvedCampaignLinkItem(linkId, "https://inboxhero.io/pricing")])
        ];

        var draft = new SegmentAiDraft(
            "Launch Clickers",
            "Opened and clicked pricing link.",
            null,
            new Criteria(
                segmentOperation: SegmentOperation.And,
                subCriteria:
                [
                    new Criteria("campaignEngagement", campaignId.ToString("N").ToUpperInvariant(), CriteriaOperation.HasOpenedCampaign),
                    new Criteria("wrongField", $"{campaignId:N}:{linkId:N}", CriteriaOperation.HasClickedSpecificLink)
                ]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, campaigns);

        result.FailureReason.Should().BeNull();
        result.Warnings.Should().BeEmpty();
        result.Criteria!.SubCriteria.Should().HaveCount(2);
        result.Criteria.SubCriteria[0].Field.Should().Be("id");
        result.Criteria.SubCriteria[0].Value.Should().Be(campaignId.ToString("D"));
        result.Criteria.SubCriteria[1].Field.Should().Be("id");
        result.Criteria.SubCriteria[1].Value.Should().Be($"{campaignId:D}:{linkId:D}");
    }

    [Fact]
    public void ValidateAndPrune_UnknownCampaignOrWrongCampaignLink_PrunesWithWarnings()
    {
        var knownCampaignId = Guid.NewGuid();
        var knownLinkId = Guid.NewGuid();
        var otherCampaignId = Guid.NewGuid();
        var wrongLinkId = Guid.NewGuid();

        SegmentAiCandidateCampaign[] campaigns =
        [
            new(knownCampaignId, "Launch", "Subject", [new ResolvedCampaignLinkItem(knownLinkId, "https://inboxhero.io/a")])
        ];

        var draft = new SegmentAiDraft(
            "Engagement",
            "Filter",
            null,
            new Criteria(
                segmentOperation: SegmentOperation.And,
                subCriteria:
                [
                    new Criteria("id", knownCampaignId.ToString("D"), CriteriaOperation.HasOpenedCampaign),
                    new Criteria("id", otherCampaignId.ToString("D"), CriteriaOperation.HasNotOpenedCampaign),
                    new Criteria("id", $"{knownCampaignId:D}:{wrongLinkId:D}", CriteriaOperation.HasClickedSpecificLink)
                ]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, campaigns);

        result.FailureReason.Should().BeNull();
        result.Criteria!.SubCriteria.Should().ContainSingle(c => c.Operation == CriteriaOperation.HasOpenedCampaign);
        result.Warnings.Should().HaveCount(2);
        result.Warnings.Should().Contain(w => w.Contains("unknown or unauthorized campaign", StringComparison.OrdinalIgnoreCase));
        result.Warnings.Should().Contain(w => w.Contains("unknown link", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateAndPrune_Depth2PreservedAndDepth3Pruned()
    {
        var draft = new SegmentAiDraft(
            "Depth Test",
            "Nested groups",
            null,
            new Criteria(
                segmentOperation: SegmentOperation.And,
                subCriteria:
                [
                    new Criteria(
                        segmentOperation: SegmentOperation.Or,
                        subCriteria:
                        [
                            new Criteria("company", "Acme", CriteriaOperation.Equals),
                            new Criteria("company", "Globex", CriteriaOperation.Equals),
                            new Criteria(
                                segmentOperation: SegmentOperation.And,
                                subCriteria: [new Criteria("jobTitle", "CTO", CriteriaOperation.Equals)])
                        ]),
                    new Criteria("email", "@example.com", CriteriaOperation.Contains)
                ]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.FailureReason.Should().BeNull();
        result.Criteria.Should().NotBeNull();
        result.Criteria.SubCriteria.Should().HaveCount(2);
        result.Criteria.SubCriteria[0].SegmentOperation.Should().Be(SegmentOperation.Or);
        result.Criteria.SubCriteria[0].SubCriteria.Should().HaveCount(2);
        result.Warnings.Should().ContainSingle(w => w.Contains("maximum depth of 2", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ValidateAndPrune_ExceedsMaxLeaves_TruncatesAt15WithWarning()
    {
        List<Criteria> leaves = [];
        for (var i = 0; i < 18; i++)
        {
            leaves.Add(new Criteria("company", $"Company{i}", CriteriaOperation.Equals));
        }

        var draft = new SegmentAiDraft("Many Rules", "Many", null, new Criteria(segmentOperation: SegmentOperation.Or, subCriteria: leaves));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.FailureReason.Should().BeNull();
        result.Criteria!.SubCriteria.Should().HaveCount(SegmentCriteriaAiValidator.MaxLeaves);
        result.Warnings.Should().ContainSingle(w => w.Contains("15", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("email", CriteriaOperation.GreaterThan, "10")]
    [InlineData("customFields.number.lead_score", CriteriaOperation.Contains, "50")]
    [InlineData("customFields.number.lead_score", CriteriaOperation.GreaterThan, "NaN")]
    [InlineData("customFields.date.renewal_date", CriteriaOperation.GreaterThan, "not-a-date")]
    [InlineData("customFields.boolean.is_vip", CriteriaOperation.GreaterThan, "true")]
    [InlineData("customFields.boolean.is_vip", CriteriaOperation.Equals, "maybe")]
    [InlineData("unknown_field", CriteriaOperation.Equals, "abc")]
    public void ValidateAndPrune_AllLeavesInvalid_ReturnsNullCriteriaWithFailureReason(
        string field,
        CriteriaOperation operation,
        string value)
    {
        var draft = new SegmentAiDraft(
            "Invalid",
            "Bad",
            ["Model warning"],
            new Criteria(segmentOperation: SegmentOperation.And, subCriteria: [new Criteria(field, value, operation)]));

        var result = SegmentCriteriaAiValidator.ValidateAndPrune(draft, SampleCustomFields, []);

        result.Criteria.Should().BeNull();
        result.FailureReason.Should().NotBeNullOrWhiteSpace();
        result.Warnings.Should().HaveCountGreaterThanOrEqualTo(2);
    }

    [Fact]
    public void ValidateAndPrune_NullDraft_ReturnsFailureReason()
    {
        var result = SegmentCriteriaAiValidator.ValidateAndPrune(null, SampleCustomFields, []);

        result.Criteria.Should().BeNull();
        result.FailureReason.Should().Contain("did not produce any segment criteria");
    }
}
