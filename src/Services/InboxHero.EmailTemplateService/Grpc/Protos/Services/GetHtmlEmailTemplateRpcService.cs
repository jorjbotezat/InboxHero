using Grpc.Core;

using InboxHero.EmailTemplateService.Grpc.Protos.EmailTemplate;

namespace InboxHero.EmailTemplateService.Grpc.Protos.Services;

public sealed class GetHtmlEmailTemplateRpcService(
    EmailTemplateDbContext dbContext,
    ITemplateStorageService storageService) : GetHtmlEmailTemplateService.GetHtmlEmailTemplateServiceBase
{
    public override async Task<GetHtmlEmailTemplateResponse> GetHtmlEmailTemplate(GetHtmlEmailTemplateRequest request, ServerCallContext context)
    {

        if (!Guid.TryParse(request.TemplateId, out var templateId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid email template ID format"));
        }

        if (!Guid.TryParse(request.TenantId, out var tenantId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "Invalid tenant ID format"));
        }

        var emailTemplate = await dbContext.EmailTemplates
            .AsNoTracking()
            .FirstOrDefaultAsync(et => et.Id == templateId && et.TenantId == tenantId, context.CancellationToken);

        if (emailTemplate is null)
        {
            throw new RpcException(new Status(StatusCode.NotFound, "Email template not found"));
        }

        var html = await storageService.GetHtmlAsync(tenantId, templateId, context.CancellationToken);

        return new GetHtmlEmailTemplateResponse
        {
            HtmlContent = html
        };
    }
}
