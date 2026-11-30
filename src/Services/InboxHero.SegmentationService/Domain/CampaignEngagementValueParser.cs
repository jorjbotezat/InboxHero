namespace InboxHero.SegmentationService.Domain;

public static class CampaignEngagementValueParser
{
    public static bool TryParseCampaignId(string? value, out string campaignDocId)
    {
        campaignDocId = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.AsSpan().Trim();
        if (trimmed.Contains(':') || !TryParseNonEmptyGuid(trimmed, out var campaignGuid))
        {
            return false;
        }

        campaignDocId = campaignGuid.ToString("N");
        return true;
    }

    public static bool TryParseLinkInCampaign(
        string? value,
        out string campaignDocId,
        out string linkLookupDocId)
    {
        campaignDocId = string.Empty;
        linkLookupDocId = string.Empty;
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var trimmed = value.AsSpan().Trim();
        var colonIndex = trimmed.IndexOf(':');
        if (colonIndex < 0)
        {
            return false;
        }

        var campaignPart = trimmed[..colonIndex];
        var linkPart = trimmed[(colonIndex + 1)..];
        if (linkPart.Contains(':')
            || !TryParseNonEmptyGuid(campaignPart, out var parsedCampaignGuid)
            || !TryParseNonEmptyGuid(linkPart, out var parsedLinkGuid))
        {
            return false;
        }

        campaignDocId = parsedCampaignGuid.ToString("N");
        linkLookupDocId = $"{parsedCampaignGuid:N}:{parsedLinkGuid:N}";
        return true;
    }

    private static bool TryParseNonEmptyGuid(ReadOnlySpan<char> input, out Guid guid)
    {
        var trimmed = input.Trim();
        return (Guid.TryParseExact(trimmed, "D", out guid) || Guid.TryParseExact(trimmed, "N", out guid))
            && guid != Guid.Empty;
    }
}
