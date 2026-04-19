namespace InboxHero.CampaignService.Infrastructure.Cache;

public static class CampaignCacheKeys
{
    public static string Contacts(Guid tenantId, Guid campaignId) 
        => $"campaign:contacts:{tenantId}:{campaignId}";
    
    public static string PendingContacts(Guid tenantId, Guid campaignId) 
        => $"campaign:contacts:pending:{tenantId}:{campaignId}";
    
    public static string HtmlTemplate(Guid tenantId, Guid campaignId) 
        => $"campaign:htmltemplate:{tenantId}:{campaignId}";
    
    public static string Metadata(Guid tenantId, Guid campaignId) 
        => $"campaign:metadata:{tenantId}:{campaignId}";
    
    public static string Links(Guid tenantId, Guid campaignId) 
        => $"campaign:links:{tenantId}:{campaignId}";
    
    public static string Segmentation(Guid tenantId, Guid segmentId) 
        => $"campaign:segmentation:{tenantId}:{segmentId}";
}
