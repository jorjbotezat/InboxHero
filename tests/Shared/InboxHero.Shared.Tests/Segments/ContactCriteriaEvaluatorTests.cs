namespace InboxHero.Shared.Tests.Segments;

public sealed class ContactCriteriaEvaluatorTests
{
    private static readonly ContactSearchDocument SampleContact = new()
    {
        TenantId = Guid.NewGuid(),
        Id = Guid.NewGuid(),
        Email = "alice@acme.com",
        FirstName = "Alice",
        LastName = "Smith",
        PhoneNumber = "+1-555-0100",
        Company = "Acme Corp",
        JobTitle = "VP Engineering",
        CreatedAt = new DateTime(2026, 6, 15, 12, 0, 0, DateTimeKind.Utc),
        LastModifiedAt = new DateTime(2026, 7, 1, 8, 30, 0, DateTimeKind.Utc),
        CustomFields = new ContactCustomFieldsDocument
        {
            Strings = { ["tier"] = "Enterprise" },
            Numbers = { ["lead_score"] = 85.5 },
            Dates = { ["renewal_date"] = new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero) },
            Booleans = { ["is_vip"] = true }
        }
    };

    [Theory]
    [InlineData("email", SegmentCriteriaOperation.Equals, "ALICE@ACME.COM", true)]
    [InlineData("email", SegmentCriteriaOperation.NotEquals, "bob@acme.com", true)]
    [InlineData("email", SegmentCriteriaOperation.NotEquals, "alice@acme.com", false)]
    [InlineData("company", SegmentCriteriaOperation.Contains, "acme", true)]
    [InlineData("company", SegmentCriteriaOperation.Contains, "globex", false)]
    [InlineData("firstName", SegmentCriteriaOperation.Equals, "Alice", true)]
    [InlineData("lastName", SegmentCriteriaOperation.Equals, "Smith", true)]
    [InlineData("phoneNumber", SegmentCriteriaOperation.Contains, "555", true)]
    [InlineData("jobTitle", SegmentCriteriaOperation.Contains, "Engineering", true)]
    [InlineData("customFields.string.tier", SegmentCriteriaOperation.Equals, "enterprise", true)]
    [InlineData("customFields.string.missing", SegmentCriteriaOperation.Equals, "foo", false)]
    [InlineData("customFields.string.missing", SegmentCriteriaOperation.NotEquals, "foo", true)]
    [InlineData("customFields.string.missing", SegmentCriteriaOperation.Contains, "foo", false)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.Equals, "85.5", true)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.NotEquals, "50", true)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.NotEquals, "85.5", false)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.GreaterThan, "80", true)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.GreaterThan, "90", false)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.LessThan, "90", true)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.LessThan, "80", false)]
    [InlineData("customFields.number.missing", SegmentCriteriaOperation.GreaterThan, "10", false)]
    [InlineData("customFields.number.missing", SegmentCriteriaOperation.NotEquals, "10", true)]
    [InlineData("customFields.number.lead_score", SegmentCriteriaOperation.Equals, "not-a-number", false)]
    [InlineData("customFields.boolean.is_vip", SegmentCriteriaOperation.Equals, "true", true)]
    [InlineData("customFields.boolean.is_vip", SegmentCriteriaOperation.Equals, "false", false)]
    [InlineData("customFields.boolean.is_vip", SegmentCriteriaOperation.NotEquals, "false", true)]
    [InlineData("customFields.boolean.missing", SegmentCriteriaOperation.Equals, "true", false)]
    [InlineData("customFields.boolean.missing", SegmentCriteriaOperation.NotEquals, "true", true)]
    [InlineData("customFields.boolean.is_vip", SegmentCriteriaOperation.Equals, "invalid", false)]
    [InlineData("createdAt", SegmentCriteriaOperation.Equals, "2026-06-15T12:00:00Z", true)]
    [InlineData("createdAt", SegmentCriteriaOperation.GreaterThan, "2026-06-01T00:00:00Z", true)]
    [InlineData("createdAt", SegmentCriteriaOperation.LessThan, "2026-07-01T00:00:00Z", true)]
    [InlineData("lastModifiedAt", SegmentCriteriaOperation.GreaterThan, "2026-06-30T00:00:00Z", true)]
    [InlineData("customFields.date.renewal_date", SegmentCriteriaOperation.Equals, "2026-12-31T00:00:00Z", true)]
    [InlineData("customFields.date.renewal_date", SegmentCriteriaOperation.GreaterThan, "2026-12-01T00:00:00Z", true)]
    [InlineData("customFields.date.renewal_date", SegmentCriteriaOperation.LessThan, "2027-01-01T00:00:00Z", true)]
    [InlineData("customFields.date.missing", SegmentCriteriaOperation.NotEquals, "2026-12-31T00:00:00Z", true)]
    [InlineData("customFields.date.renewal_date", SegmentCriteriaOperation.Equals, "bad-date", false)]
    public void Evaluate_LeafFields_ReturnsExpectedResult(
        string field,
        SegmentCriteriaOperation operation,
        string value,
        bool expected)
    {
        var criteria = new SegmentCriteria(field, value, operation);

        ContactCriteriaEvaluator.Evaluate(SampleContact, criteria).Should().Be(expected);
    }

    [Fact]
    public void Evaluate_NestedAndOrTree_EvaluatesCorrectly()
    {
        var tree = new SegmentCriteria(
            segmentOperation: SegmentLogicalOperation.And,
            subCriteria:
            [
                new SegmentCriteria("customFields.boolean.is_vip", "true", SegmentCriteriaOperation.Equals),
                new SegmentCriteria(
                    segmentOperation: SegmentLogicalOperation.Or,
                    subCriteria:
                    [
                        new SegmentCriteria("company", "Globex", SegmentCriteriaOperation.Equals),
                        new SegmentCriteria("customFields.number.lead_score", "80", SegmentCriteriaOperation.GreaterThan)
                    ])
            ]);

        ContactCriteriaEvaluator.Evaluate(SampleContact, tree).Should().BeTrue();
    }

    [Fact]
    public async Task EvaluateAsync_WithBehavioralLeaf_DelegatesToBehavioralEvaluator()
    {
        var campaignId = Guid.NewGuid().ToString();
        var tree = new SegmentCriteria(
            segmentOperation: SegmentLogicalOperation.And,
            subCriteria:
            [
                new SegmentCriteria("company", "Acme", SegmentCriteriaOperation.Contains),
                new SegmentCriteria("engagement", campaignId, SegmentCriteriaOperation.HasOpenedCampaign)
            ]);

        ContactCriteriaEvaluator.ContainsBehavioralCriteria(tree).Should().BeTrue();

        var called = false;
        var result = await ContactCriteriaEvaluator.EvaluateAsync(
            SampleContact,
            tree,
            (op, val, _) =>
            {
                called = true;
                op.Should().Be(SegmentCriteriaOperation.HasOpenedCampaign);
                val.Should().Be(campaignId);
                return ValueTask.FromResult(true);
            },
            TestContext.Current.CancellationToken);

        called.Should().BeTrue();
        result.Should().BeTrue();
    }

    [Fact]
    public void SegmentCriteria_DeserializesFromSegmentationServiceJsonShape()
    {
        const string json = """
            {
              "segmentOperation": "And",
              "subCriteria": [
                { "field": "company", "value": "Acme", "operation": "Contains" },
                { "field": "customFields.number.lead_score", "value": "80", "operation": "GreaterThan" }
              ]
            }
            """;

        var criteria = JsonSerializer.Deserialize(json, SharedContractsJsonContext.Default.SegmentCriteria);

        criteria.Should().NotBeNull();
        ContactCriteriaEvaluator.Evaluate(SampleContact, criteria).Should().BeTrue();
    }
}
