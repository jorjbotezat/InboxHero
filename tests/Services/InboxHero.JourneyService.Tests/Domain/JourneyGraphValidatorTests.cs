namespace InboxHero.JourneyService.Tests.Domain;

public sealed class JourneyGraphValidatorTests
{
    [Fact]
    public void Validate_ValidConvergingDag_ReturnsValid()
    {
        var email1 = Guid.NewGuid();
        var email2 = Guid.NewGuid();
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "e1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("e1", JourneyNodeType.SendEmail, NextNodeId: "d1", CampaignId: email1),
            new JourneyNodeDefinition("d1", JourneyNodeType.Delay, NextNodeId: "c1", DurationValue: 2, DurationUnit: DelayDurationUnit.Hours),
            new JourneyNodeDefinition(
                "c1",
                JourneyNodeType.Condition,
                ConditionKind: JourneyConditionKind.Engagement,
                SourceCampaignId: email1,
                EngagementOperator: JourneyEngagementOperator.HasOpened,
                TrueNodeId: "e2",
                FalseNodeId: "e2"),
            new JourneyNodeDefinition("e2", JourneyNodeType.SendEmail, CampaignId: email2)
        ]);

        var result = JourneyGraphValidator.Validate(graph);

        result.IsValid.Should().BeTrue();
        result.Errors.Should().BeEmpty();
    }

    [Fact]
    public void Validate_GraphWithCycle_ReturnsInvalid()
    {
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "d1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("d1", JourneyNodeType.Delay, NextNodeId: "d2", DurationValue: 1, DurationUnit: DelayDurationUnit.Hours),
            new JourneyNodeDefinition("d2", JourneyNodeType.Delay, NextNodeId: "d1", DurationValue: 1, DurationUnit: DelayDurationUnit.Hours)
        ]);

        var result = JourneyGraphValidator.Validate(graph);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("cycle", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_UnreachableNode_ReturnsInvalid()
    {
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("orphan", JourneyNodeType.Delay, DurationValue: 5, DurationUnit: DelayDurationUnit.Minutes)
        ]);

        var result = JourneyGraphValidator.Validate(graph);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("unreachable", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Validate_SecondsDelay_AllowedOnlyWhenFlagEnabled()
    {
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "d1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition("d1", JourneyNodeType.Delay, DurationValue: 10, DurationUnit: DelayDurationUnit.Seconds)
        ]);

        JourneyGraphValidator.Validate(graph, allowSecondsDelay: false).IsValid.Should().BeFalse();
        JourneyGraphValidator.Validate(graph, allowSecondsDelay: true).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Validate_EngagementConditionReferencingNonAncestorCampaign_ReturnsInvalid()
    {
        var unrelatedCampaignId = Guid.NewGuid();
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "c1", TriggerType: JourneyTriggerType.ContactCreated),
            new JourneyNodeDefinition(
                "c1",
                JourneyNodeType.Condition,
                ConditionKind: JourneyConditionKind.Engagement,
                SourceCampaignId: unrelatedCampaignId,
                EngagementOperator: JourneyEngagementOperator.HasOpened)
        ]);

        var result = JourneyGraphValidator.Validate(graph);

        result.IsValid.Should().BeFalse();
        result.Errors.Should().Contain(e => e.Contains("not the trigger campaign or an upstream SendEmail", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_EngagementConditionReferencingCampaignCompletedTrigger_ReturnsValid()
    {
        var triggerCampaignId = Guid.NewGuid();
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, NextNodeId: "c1", TriggerType: JourneyTriggerType.CampaignCompleted, CampaignId: triggerCampaignId),
            new JourneyNodeDefinition(
                "c1",
                JourneyNodeType.Condition,
                ConditionKind: JourneyConditionKind.Engagement,
                SourceCampaignId: triggerCampaignId,
                EngagementOperator: JourneyEngagementOperator.HasClickedAnyLink)
        ]);

        JourneyGraphValidator.Validate(graph).IsValid.Should().BeTrue();
    }
}
