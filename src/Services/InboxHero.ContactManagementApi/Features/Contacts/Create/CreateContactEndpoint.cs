namespace InboxHero.ContactManagement.Features.Contacts.Create;

public sealed class CreateContactEndpoint : IEndpoint
{
    public void MapEndpoint(IEndpointRouteBuilder app)
    {
        app.MapPost(
                "/contacts",
                async (CreateContactCommand command, ISender sender, LinkGenerator linker, CancellationToken cancellationToken) =>
                    await HandleAsync(command, sender, linker, cancellationToken: cancellationToken)
            )
            .Produces<Contact>(StatusCodes.Status201Created)
            .WithTags(nameof(Contact))
            .WithName(nameof(CreateContactEndpoint))
            .WithSummary("Create contact")
            .WithDescription("Create a new contact");
    }

    public async Task<Created<Contact>> HandleAsync(
        CreateContactCommand command,
        ISender sender,
        LinkGenerator linker,
        CancellationToken cancellationToken)
    {
        command = command with
        {
            TenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af")
        };
        var result = await sender.Send(command, cancellationToken);

        var path = linker.GetPathByName(nameof(GetContactEndpoint), new { id = result.Id });

        return TypedResults.Created(path, result);
    }
}
