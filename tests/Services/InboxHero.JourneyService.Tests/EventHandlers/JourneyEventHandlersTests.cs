namespace InboxHero.JourneyService.Tests.EventHandlers;

public sealed class JourneyEventHandlersTests
{
    [Fact]
    public async Task ContactDeletedDomainEventHandler_ExitsActiveEnrollments()
    {
        var options = new DbContextOptionsBuilder<JourneyDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new JourneyDbContext(options);

        var tenantId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var enrollment = new JourneyEnrollment(tenantId, Guid.NewGuid(), Guid.NewGuid(), 1, contactId, 1, "d1", DateTime.UtcNow);
        enrollment.EnterDelay("d1", DateTime.UtcNow.AddHours(1));
        db.JourneyEnrollments.Add(enrollment);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var handler = new ContactDeletedDomainEventHandler(db, NullLogger<ContactDeletedDomainEventHandler>.Instance);
        await handler.Handle(
            new ContactDeletedDomainEvent(tenantId, contactId, "bye@acme.com", "Bye", null, DateTime.UtcNow, null, DateTime.UtcNow),
            TestContext.Current.CancellationToken);

        var reloaded = await db.JourneyEnrollments.SingleAsync(TestContext.Current.CancellationToken);
        reloaded.Status.Should().Be(JourneyEnrollmentStatus.Exited);
        reloaded.ExitReason.Should().Be(JourneyExitReason.ContactDeleted);
    }

    [Fact]
    public async Task EmailSentAndFailedHandlers_ForwardOnlyWhenJourneyEnrollmentIdPresent()
    {
        var runner = Substitute.For<IJourneyEnrollmentRunner>();
        var sentHandler = new EmailSentEventHandler(runner);
        var failedHandler = new EmailFailedEventHandler(runner);

        var tenantId = Guid.NewGuid();
        var campaignId = Guid.NewGuid();
        var contactId = Guid.NewGuid();
        var enrollmentId = Guid.NewGuid();

        // Broadcast events (null JourneyEnrollmentId) are ignored
        await sentHandler.Handle(new EmailSentEvent(campaignId, tenantId, contactId, DateTime.UtcNow), TestContext.Current.CancellationToken);
        await failedHandler.Handle(new EmailFailedEvent(campaignId, tenantId, contactId, "bounce", DateTime.UtcNow), TestContext.Current.CancellationToken);

        await runner.DidNotReceive().HandleEmailSentAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
        await runner.DidNotReceive().HandleEmailFailedAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>());

        // JourneyStep events (with JourneyEnrollmentId) are forwarded
        await sentHandler.Handle(new EmailSentEvent(campaignId, tenantId, contactId, DateTime.UtcNow, enrollmentId), TestContext.Current.CancellationToken);
        await failedHandler.Handle(new EmailFailedEvent(campaignId, tenantId, contactId, "bounce", DateTime.UtcNow, enrollmentId), TestContext.Current.CancellationToken);

        await runner.Received(1).HandleEmailSentAsync(tenantId, campaignId, contactId, enrollmentId, Arg.Any<CancellationToken>());
        await runner.Received(1).HandleEmailFailedAsync(tenantId, campaignId, contactId, enrollmentId, "bounce", Arg.Any<CancellationToken>());
    }
}
