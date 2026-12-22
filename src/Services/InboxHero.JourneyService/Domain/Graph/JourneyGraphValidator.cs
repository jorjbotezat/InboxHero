namespace InboxHero.JourneyService.Domain.Graph;

public static class JourneyGraphValidator
{
    public const int MaxNodes = 50;

    public static JourneyGraphValidationResult Validate(
        JourneyGraphDefinition? graph,
        bool allowSecondsDelay = false)
    {
        if (graph is null || graph.Nodes is null || graph.Nodes.Count == 0)
        {
            return JourneyGraphValidationResult.Invalid(["Journey graph must contain at least a Trigger node."]);
        }

        List<string> errors = [];
        if (graph.Nodes.Count > MaxNodes)
        {
            errors.Add($"Journey graph cannot exceed {MaxNodes} nodes.");
        }

        var nodeMap = BuildNodeMap(graph.Nodes, errors);
        var triggers = graph.Nodes.Where(n => n.Type == JourneyNodeType.Trigger).ToList();
        if (triggers.Count != 1)
        {
            errors.Add("Journey graph must contain exactly one Trigger node.");
            return JourneyGraphValidationResult.Invalid(errors);
        }

        var root = triggers[0];
        ValidateTargets(graph.Nodes, nodeMap, errors);
        ValidateNodeConfigs(graph.Nodes, allowSecondsDelay, errors);

        if (errors.Count == 0)
        {
            ValidateAcyclicAndReachable(root, nodeMap, errors);
            ValidateEngagementAncestors(root, nodeMap, errors);
        }

        return errors.Count == 0
            ? JourneyGraphValidationResult.Valid()
            : JourneyGraphValidationResult.Invalid(errors);
    }

    private static Dictionary<string, JourneyNodeDefinition> BuildNodeMap(
        List<JourneyNodeDefinition> nodes,
        List<string> errors)
    {
        Dictionary<string, JourneyNodeDefinition> map = [with(StringComparer.Ordinal)];
        foreach (var node in nodes)
        {
            if (string.IsNullOrWhiteSpace(node.Id))
            {
                errors.Add("Every node must have a non-empty Id.");
                continue;
            }

            if (!map.TryAdd(node.Id, node))
            {
                errors.Add($"Duplicate node Id '{node.Id}'.");
            }
        }

        return map;
    }

    private static void ValidateTargets(
        List<JourneyNodeDefinition> nodes,
        Dictionary<string, JourneyNodeDefinition> nodeMap,
        List<string> errors)
    {
        foreach (var node in nodes)
        {
            foreach (var target in node.GetOutgoingTargets())
            {
                if (!nodeMap.ContainsKey(target))
                {
                    errors.Add($"Node '{node.Id}' references unknown target node '{target}'.");
                }
                else if (string.Equals(target, node.Id, StringComparison.Ordinal))
                {
                    errors.Add($"Node '{node.Id}' cannot reference itself.");
                }
            }
        }
    }

    private static void ValidateNodeConfigs(
        List<JourneyNodeDefinition> nodes,
        bool allowSecondsDelay,
        List<string> errors)
    {
        foreach (var node in nodes)
        {
            switch (node.Type)
            {
                case JourneyNodeType.Trigger:
                    ValidateTriggerNode(node, errors);
                    break;
                case JourneyNodeType.SendEmail:
                    if (!node.CampaignId.HasValue || node.CampaignId.Value == Guid.Empty)
                    {
                        errors.Add($"SendEmail node '{node.Id}' must specify a CampaignId.");
                    }

                    break;
                case JourneyNodeType.Delay:
                    ValidateDelayNode(node, allowSecondsDelay, errors);
                    break;
                case JourneyNodeType.Condition:
                    ValidateConditionNode(node, errors);
                    break;
            }
        }
    }

    private static void ValidateTriggerNode(JourneyNodeDefinition node, List<string> errors)
    {
        if (node.TriggerType is null)
        {
            errors.Add($"Trigger node '{node.Id}' must specify a TriggerType.");
            return;
        }

        if (node.TriggerType == JourneyTriggerType.SegmentMatched &&
            (!node.SegmentId.HasValue || node.SegmentId.Value == Guid.Empty))
        {
            errors.Add($"SegmentMatched trigger node '{node.Id}' must specify a SegmentId.");
        }

        if (node.TriggerType == JourneyTriggerType.CampaignCompleted &&
            (!node.CampaignId.HasValue || node.CampaignId.Value == Guid.Empty))
        {
            errors.Add($"CampaignCompleted trigger node '{node.Id}' must specify a CampaignId.");
        }
    }

    private static void ValidateDelayNode(JourneyNodeDefinition node, bool allowSecondsDelay, List<string> errors)
    {
        if (node.DurationValue is null or <= 0)
        {
            errors.Add($"Delay node '{node.Id}' must have a positive DurationValue.");
        }

        if (node.DurationUnit is null)
        {
            errors.Add($"Delay node '{node.Id}' must specify a DurationUnit.");
            return;
        }

        if (node.DurationUnit == DelayDurationUnit.Seconds && !allowSecondsDelay)
        {
            errors.Add($"Delay node '{node.Id}' cannot use Seconds outside Development/Test environments.");
        }
    }

    private static void ValidateConditionNode(JourneyNodeDefinition node, List<string> errors)
    {
        if (node.ConditionKind is null)
        {
            errors.Add($"Condition node '{node.Id}' must specify a ConditionKind.");
            return;
        }

        if (node.ConditionKind == JourneyConditionKind.Engagement)
        {
            if (!node.SourceCampaignId.HasValue || node.SourceCampaignId.Value == Guid.Empty)
            {
                errors.Add($"Engagement condition node '{node.Id}' must specify a SourceCampaignId.");
            }

            if (node.EngagementOperator is null)
            {
                errors.Add($"Engagement condition node '{node.Id}' must specify an EngagementOperator.");
            }

            if (node.EngagementOperator == JourneyEngagementOperator.HasClickedSpecificLink &&
                (!node.LinkId.HasValue || node.LinkId.Value == Guid.Empty))
            {
                errors.Add($"Engagement condition node '{node.Id}' requires a LinkId for HasClickedSpecificLink.");
            }
        }
        else if ((!node.SegmentId.HasValue || node.SegmentId.Value == Guid.Empty) && node.Criteria is null)
        {
            errors.Add($"SegmentOrAttribute condition node '{node.Id}' must specify a SegmentId or Criteria.");
        }
    }

    private static void ValidateAcyclicAndReachable(
        JourneyNodeDefinition root,
        Dictionary<string, JourneyNodeDefinition> nodeMap,
        List<string> errors)
    {
        HashSet<string> visiting = [with(StringComparer.Ordinal)];
        HashSet<string> visited = [with(StringComparer.Ordinal)];
        if (HasCycleDfs(root.Id, nodeMap, visiting, visited))
        {
            errors.Add("Journey graph contains a cycle. Only acyclic DAG topologies are allowed.");
            return;
        }

        foreach (var nodeId in nodeMap.Keys.Where(id => !visited.Contains(id)))
        {
            errors.Add($"Node '{nodeId}' is unreachable from the Trigger node.");
        }
    }

    private static bool HasCycleDfs(
        string nodeId,
        Dictionary<string, JourneyNodeDefinition> nodeMap,
        HashSet<string> visiting,
        HashSet<string> visited)
    {
        visiting.Add(nodeId);
        var node = nodeMap[nodeId];

        foreach (var target in node.GetOutgoingTargets())
        {
            if (visiting.Contains(target) || (!visited.Contains(target) && HasCycleDfs(target, nodeMap, visiting, visited)))
            {
                return true;
            }
        }

        visiting.Remove(nodeId);
        visited.Add(nodeId);
        return false;
    }

    private static void ValidateEngagementAncestors(
        JourneyNodeDefinition root,
        Dictionary<string, JourneyNodeDefinition> nodeMap,
        List<string> errors)
    {
        var reverseEdges = BuildReverseEdges(nodeMap);
        foreach (var node in nodeMap.Values)
        {
            if (node.Type != JourneyNodeType.Condition ||
                node.ConditionKind != JourneyConditionKind.Engagement ||
                !node.SourceCampaignId.HasValue)
            {
                continue;
            }

            if (root.TriggerType == JourneyTriggerType.CampaignCompleted &&
                root.CampaignId == node.SourceCampaignId)
            {
                continue;
            }

            if (!HasUpstreamSendEmailAncestor(node.Id, node.SourceCampaignId.Value, nodeMap, reverseEdges))
            {
                errors.Add(
                    $"Engagement condition node '{node.Id}' references campaign '{node.SourceCampaignId.Value}' which is not the trigger campaign or an upstream SendEmail node.");
            }
        }
    }

    private static Dictionary<string, List<string>> BuildReverseEdges(Dictionary<string, JourneyNodeDefinition> nodeMap)
    {
        Dictionary<string, List<string>> reverse = [with(StringComparer.Ordinal)];
        foreach (var node in nodeMap.Values)
        {
            foreach (var target in node.GetOutgoingTargets())
            {
                if (!reverse.TryGetValue(target, out var parents))
                {
                    parents = [];
                    reverse[target] = parents;
                }

                parents.Add(node.Id);
            }
        }

        return reverse;
    }

    private static bool HasUpstreamSendEmailAncestor(
        string startNodeId,
        Guid campaignId,
        Dictionary<string, JourneyNodeDefinition> nodeMap,
        Dictionary<string, List<string>> reverseEdges)
    {
        HashSet<string> visited = [with(StringComparer.Ordinal)];
        Queue<string> queue = new();
        queue.Enqueue(startNodeId);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!reverseEdges.TryGetValue(current, out var parents))
            {
                continue;
            }

            foreach (var parentId in parents)
            {
                if (!visited.Add(parentId))
                {
                    continue;
                }

                var parent = nodeMap[parentId];
                if (parent.Type == JourneyNodeType.SendEmail && parent.CampaignId == campaignId)
                {
                    return true;
                }

                queue.Enqueue(parentId);
            }
        }

        return false;
    }
}
