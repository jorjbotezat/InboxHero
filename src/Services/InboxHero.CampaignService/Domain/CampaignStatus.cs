namespace InboxHero.CampaignService.Domain;

public enum CampaignStatus
{
    Draft = 0,
    Scheduled = 1,
    Starting = 2,
    Running = 3,
    Paused = 4,
    Completed = 5,
    Cancelled = 6,
    Failed = 7,
}
