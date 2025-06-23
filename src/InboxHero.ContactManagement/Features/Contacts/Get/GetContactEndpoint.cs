using System.Net;
using InboxHero.ContactManagement.Domain.ContactAggregate;
using MediatR;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace InboxHero.ContactManagement.Features.Contacts.Get
{
    public sealed class GetContactEndpoint
    {
        public void MapEndpoint(IEndpointRouteBuilder app)
        {
            app.MapGet(
                    "/baskets/{id:guid}",
                    async (Guid id, ISender sender, CancellationToken cancellationToken) =>
                        await HandleAsync(id, sender, cancellationToken)
                )
                .Produces<Contact>(StatusCodes.Status200OK)
                .Produces<ProblemDetails>(StatusCodes.Status404NotFound)
                .WithTags(nameof(Contact))
                .WithName(nameof(GetContactEndpoint))
                .WithSummary("Get Contact")
                .WithDescription("Get a contact");
        }

        public async Task<Results<Ok<Contact>, NotFound>> HandleAsync(
            Guid id, 
            ISender sender,
            CancellationToken cancellationToken = default
        )
        {
            var tenantId = Guid.Parse("08fa3a83-ceec-411c-90f8-fff7b98f27af");
            var result = await sender.Send(new GetContactQuery(tenantId, id), cancellationToken);
            if(result is null)
            {
                return TypedResults.NotFound();
            }
            return TypedResults.Ok(result!);
        }
    }
}
