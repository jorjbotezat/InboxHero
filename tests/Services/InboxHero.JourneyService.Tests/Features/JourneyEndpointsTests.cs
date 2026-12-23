using System.Net;
using System.Net.Http.Json;

using InboxHero.Shared.Auth;
using InboxHero.Shared.Endpoints;
using InboxHero.Shared.Kernel.Results;
using InboxHero.Shared.TenantContext;

using MediatR;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;

namespace InboxHero.JourneyService.Tests.Features;

public sealed class JourneyEndpointsTests
{
    [Fact]
    public async Task AllJourneyEndpoints_RouteAndInvokeHandlersCleanly()
    {
        var tenantId = Guid.NewGuid();
        var journeyId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();
        var graph = new JourneyGraphDefinition([
            new JourneyNodeDefinition("t1", JourneyNodeType.Trigger, "Entry", TriggerType: JourneyTriggerType.ContactCreated)
        ]);
        var json = JsonSerializer.Serialize(graph, JourneyServiceJsonContext.Default.JourneyGraphDefinition);
        var journey = new Journey(tenantId, "Welcome", "Desc", ReEnrollmentPolicy.OnceEver, json);

        var sender = Substitute.For<ISender>();
        sender.Send(Arg.Any<CreateJourneyCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<GetJourneyQuery>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<UpdateJourneyDraftCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<PublishJourneyCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<PauseJourneyCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<ResumeJourneyCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<StopJourneyCommand>(), Arg.Any<CancellationToken>()).Returns(journey);
        sender.Send(Arg.Any<ListJourneysQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedResult<JourneyListItem>([], 1, 10, 0));
        sender.Send(Arg.Any<GetJourneyHistoryQuery>(), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<JourneyHistoryItem>)[]);
        sender.Send(Arg.Any<ListJourneyEnrollmentsQuery>(), Arg.Any<CancellationToken>())
            .Returns(new PaginatedResult<JourneyEnrollmentItem>([], 1, 10, 0));
        sender.Send(Arg.Any<ExitJourneyEnrollmentCommand>(), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        sender.Send(Arg.Any<GetJourneyMetricsQuery>(), Arg.Any<CancellationToken>())
            .Returns(new JourneyMetricsSnapshot(journeyId, 0, 0, 0, 0, 0, 0, [], DateTime.UtcNow));

        var tenantContext = Substitute.For<ITenantContext>();
        tenantContext.TenantId.Returns(tenantId);

        var snapshotBuilder = Substitute.For<IJourneyMetricsSnapshotBuilder>();
        snapshotBuilder.BuildAsync(tenantId, journeyId, Arg.Any<CancellationToken>())
            .Returns(new JourneyMetricsSnapshot(journeyId, 1, 1, 0, 0, 0, 0, [], DateTime.UtcNow));

        var broadcaster = Substitute.For<IJourneyMetricsBroadcaster>();
        broadcaster.SubscribeAsync(tenantId, journeyId, Arg.Any<CancellationToken>())
            .Returns(EmptyStream());

        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.ConfigureHttpJsonOptions(o =>
            o.SerializerOptions.TypeInfoResolverChain.Add(JourneyServiceJsonContext.Default));
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(InboxHeroPolicies.RequiresCampaignManagerOrTenantOwner, p => p.RequireAssertion(_ => true));
        builder.Services.AddSingleton(sender);
        builder.Services.AddSingleton(tenantContext);
        builder.Services.AddSingleton(snapshotBuilder);
        builder.Services.AddSingleton(broadcaster);
        builder.Services.AddEndpoints(typeof(InboxHero.JourneyService.IJourneyServiceApiMarker));

        await using var app = builder.Build();
        app.UseAuthorization();
        app.MapEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);

        using var client = app.GetTestClient();
        var ct = TestContext.Current.CancellationToken;

        (await client.PostAsJsonAsync("/api/journeys", new CreateJourneyRequest("Welcome", "Desc", ReEnrollmentPolicy.OnceEver, graph), ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await client.GetAsync($"/api/journeys/{journeyId}", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync("/api/journeys?page=1&pageSize=10", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PutAsJsonAsync($"/api/journeys/{journeyId}", new UpdateJourneyDraftRequest("Updated", null, ReEnrollmentPolicy.OnceEver, graph), ct))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/journeys/{journeyId}/publish", null, ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/journeys/{journeyId}/pause", null, ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/journeys/{journeyId}/resume", null, ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/journeys/{journeyId}/stop", null, ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/journeys/{journeyId}/history", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/journeys/{journeyId}/enrollments?page=1&pageSize=10", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.PostAsync($"/api/journeys/{journeyId}/enrollments/{enrollmentId}/exit", null, ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await client.GetAsync($"/api/journeys/{journeyId}/metrics", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await client.GetAsync($"/api/journeys/{journeyId}/metrics/stream", ct)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static async IAsyncEnumerable<JourneyMetricsSnapshot> EmptyStream()
    {
        await Task.CompletedTask;
        yield break;
    }
}
