

namespace InboxHero.ContactManagementApi.Features.Contacts.Update;

public class UpdateContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPut(
                "/contacts/{id:guid}",
                async ([AsParameters] UpdateContactCommand command, ISender sender) =>
                    await HandleAsync(command, sender)
            )
            .Produces<Contact>(StatusCodes.Status200OK)
            .WithTags(nameof(Contact))
            .WithName(nameof(UpdateContactEndpoint))
            .WithSummary("Update contact")
            .WithDescription("Update an existing contact");
    }

    private async Task<Ok<Contact>> HandleAsync(UpdateContactCommand command, ISender sender)
    {
        command = command with
        {
            TenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af")
        };

        var result = await sender.Send(command);
        return TypedResults.Ok(result);
    }
}
