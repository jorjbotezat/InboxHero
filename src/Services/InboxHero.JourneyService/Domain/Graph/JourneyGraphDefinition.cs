namespace InboxHero.JourneyService.Domain.Graph;

public sealed record JourneyGraphDefinition(List<JourneyNodeDefinition> Nodes)
{
    public JourneyNodeDefinition? FindNode(string? nodeId) =>
        string.IsNullOrWhiteSpace(nodeId)
            ? null
            : Nodes.FirstOrDefault(n => string.Equals(n.Id, nodeId, StringComparison.Ordinal));

    public JourneyNodeDefinition? FindTriggerNode() =>
        Nodes.FirstOrDefault(n => n.Type == JourneyNodeType.Trigger);

    public IReadOnlyList<Guid> GetReferencedJourneyStepCampaignIds() =>
    [
        .. Nodes
            .Where(n => n.Type == JourneyNodeType.SendEmail && n.CampaignId.HasValue && n.CampaignId.Value != Guid.Empty)
            .Select(n => n.CampaignId!.Value)
            .Distinct()
    ];
}
