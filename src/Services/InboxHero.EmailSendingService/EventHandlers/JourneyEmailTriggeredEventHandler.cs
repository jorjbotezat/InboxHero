using InboxHero.EmailSendingService.Grpc.Protos.EmailTemplate;

namespace InboxHero.EmailSendingService.EventHandlers;

public sealed class JourneyEmailTriggeredEventHandler(
    ILogger<JourneyEmailTriggeredEventHandler> logger,
    GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceClient getHtmlEmailTemplateClient,
    TemplateFieldReplacer templateFieldReplacer,
    IRequiredActor<EmailSenderActor> emailSenderActor)
    : IRequestHandler<JourneyEmailTriggeredEvent>
{
    private static readonly TimeSpan SendTimeout = TimeSpan.FromMinutes(2);

    public async Task Handle(JourneyEmailTriggeredEvent request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ContactEmail))
        {
            throw new InvalidOperationException("JourneyEmailTriggeredEvent.ContactEmail is required.");
        }

        var htmlContent = await getHtmlEmailTemplateClient.GetHtmlEmailTemplateAsync(
            new GetHtmlEmailTemplateRequest
            {
                TemplateId = request.TemplateId.ToString(),
                TenantId = request.TenantId.ToString()
            },
            deadline: DateTime.UtcNow.AddMinutes(2),
            cancellationToken: cancellationToken);

        (var htmlTemplate, var extractedLinks) = HtmlLinkExtractor.ExtractAndReplace(htmlContent.HtmlContent);
        var parsedTemplate = templateFieldReplacer.ParseTemplate(htmlTemplate);

        var contact = new ContactSearchDocument
        {
            TenantId = request.TenantId,
            Id = request.ContactId,
            Email = request.ContactEmail,
            FirstName = request.ContactFirstName,
            LastName = request.ContactLastName
        };

        // Journey sends are single-recipient dispatches. We reuse the existing sender actor path
        // and use JourneyId as the send correlation id for tracking/event pipelines.
        var sendResult = await emailSenderActor.ActorRef.Ask<EmailSendResult>(
            new SendEmail(
                request.JourneyId,
                request.TenantId,
                contact,
                request.FromName,
                request.FromEmail,
                request.Subject,
                parsedTemplate,
                extractedLinks),
            SendTimeout,
            cancellationToken);

        if (!sendResult.Success)
        {
            throw new InvalidOperationException(
                $"Journey email send failed for JourneyInstanceId={request.JourneyInstanceId}, ContactId={request.ContactId}. " +
                $"Reason: {sendResult.ErrorMessage ?? "unknown"}");
        }

        logger.LogInformation(
            "Journey email sent. TenantId={TenantId} JourneyId={JourneyId} JourneyInstanceId={JourneyInstanceId} ContactId={ContactId}",
            request.TenantId,
            request.JourneyId,
            request.JourneyInstanceId,
            request.ContactId);
    }
}
