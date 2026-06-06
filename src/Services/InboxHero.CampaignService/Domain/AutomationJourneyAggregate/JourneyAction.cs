namespace InboxHero.CampaignService.Domain;

public readonly record struct JourneyAction
{
    public int StepOrder { get; init; }
    public ActionType Type { get; init; }
    public Guid TemplateId { get; init; }
    public string FromName { get; init; }
    public string FromEmail { get; init; }
    public string Subject { get; init; }

    public JourneyAction(
        int stepOrder,
        ActionType type,
        Guid templateId,
        string fromName,
        string fromEmail,
        string subject)
    {
        if (stepOrder < 1)
        {
            throw new ArgumentException("StepOrder must be greater than zero.", nameof(stepOrder));
        }

        if (type != ActionType.SendEmail)
        {
            throw new ArgumentException($"Unsupported action type '{type}'.", nameof(type));
        }

        if (templateId == Guid.Empty)
        {
            throw new ArgumentException("TemplateId cannot be empty.", nameof(templateId));
        }

        if (string.IsNullOrWhiteSpace(fromName))
        {
            throw new ArgumentException("FromName cannot be null or empty.", nameof(fromName));
        }

        if (string.IsNullOrWhiteSpace(fromEmail))
        {
            throw new ArgumentException("FromEmail cannot be null or empty.", nameof(fromEmail));
        }

        if (!new EmailAddressAttribute().IsValid(fromEmail))
        {
            throw new ArgumentException("FromEmail must be a valid email address.", nameof(fromEmail));
        }

        if (string.IsNullOrWhiteSpace(subject))
        {
            throw new ArgumentException("Subject cannot be null or empty.", nameof(subject));
        }

        StepOrder = stepOrder;
        Type = type;
        TemplateId = templateId;
        FromName = fromName.Trim();
        FromEmail = fromEmail.Trim();
        Subject = subject.Trim();
    }
}
