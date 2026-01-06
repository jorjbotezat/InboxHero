namespace InboxHero.CampaignService.Domain;

public enum CampaignStatus
{
    Draft = 0,
    Scheduled = 1,
    Running = 2,
    Paused = 3,
    Completed = 4,
    Cancelled = 5
}
