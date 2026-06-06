using InboxHero.CampaignService.Domain;
using InboxHero.Shared.Exceptions;
using InboxHero.Shared.Contracts.Journeys;

namespace InboxHero.CampaignService.Tests.Domain;

public sealed class AutomationJourneyTests
{
    private static TriggerDefinition CreateTrigger(Guid? segmentId = null) =>
        new(TriggerType.SegmentCriteria, segmentId ?? Guid.NewGuid());

    private static JourneyAction CreateAction(int stepOrder, string? subject = null) =>
        new(
            stepOrder,
            ActionType.SendEmail,
            Guid.NewGuid(),
            "sender",
            "sender@test.com",
            subject ?? "Test Subject");

    private static ContactCreatedIntegrationEvent CreateContactCreatedEvent(Guid tenantId, Guid contactId, string email = "email@test.com", string? firstName = "John", string? lastName = "Doe") =>
        new(
            TenantId: tenantId,
            Id: contactId,
            Email: email,
            FirstName: firstName,
            LastName: lastName,
            PhoneNumber: null,
            Company: null,
            JobTitle: null,
            CustomFields: [],
            CreatedAt: DateTime.UtcNow,
            LastModifiedAt: DateTime.UtcNow,
            OccurredOnUtc: DateTime.UtcNow);

    private static ContactUpdatedIntegrationEvent CreateContactUpdatedEvent(Guid tenantId, Guid contactId, string email = "email@test.com", string? firstName = "John", string? lastName = "Doe") =>
        new(
            TenantId: tenantId,
            Id: contactId,
            Email: email,
            FirstName: firstName,
            LastName: lastName,
            PhoneNumber: null,
            Company: null,
            JobTitle: null,
            CustomFields: [],
            CreatedAt: DateTime.UtcNow,
            LastModifiedAt: DateTime.UtcNow,
            OccurredOnUtc: DateTime.UtcNow);

    [Fact]
    public void Constructor_WithValidParameters_CreatesJourneyInDraftStatusAndRaisesDomainEvent()
    {
        var tenantId = Guid.NewGuid();
        var name = "Welcome Automation";
        var trigger = CreateTrigger();
        var actions = new[] { CreateAction(1) };

        var journey = new AutomationJourney(tenantId, name, trigger, actions);

        journey.TenantId.Should().Be(tenantId);
        journey.Name.Should().Be(name);
        journey.TriggerDefinition.Should().Be(trigger);
        journey.SegmentId.Should().Be(trigger.SegmentId);
        journey.Status.Should().Be(JourneyStatus.Draft);
        journey.Actions.Should().ContainSingle().And.Contain(actions[0]);

        journey.DomainEvents.Should().ContainSingle()
            .Which.Should().BeOfType<AutomationJourneyCreatedDomainEvent>();
    }

    [Fact]
    public void Constructor_WithEmptyTenantId_ThrowsArgumentException()
    {
        var act = () => new AutomationJourney(Guid.Empty, "Test", CreateTrigger(), [CreateAction(1)]);
        act.Should().Throw<ArgumentException>().WithMessage("*TenantId*");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Constructor_WithEmptyName_ThrowsArgumentException(string? name)
    {
        var act = () => new AutomationJourney(Guid.NewGuid(), name!, CreateTrigger(), [CreateAction(1)]);
        act.Should().Throw<ArgumentException>().WithMessage("*Name*");
    }

    [Fact]
    public void Constructor_WithNameTooLong_ThrowsArgumentException()
    {
        var name = new string('A', 201);
        var act = () => new AutomationJourney(Guid.NewGuid(), name, CreateTrigger(), [CreateAction(1)]);
        act.Should().Throw<ArgumentException>().WithMessage("*Name*");
    }

    [Fact]
    public void Constructor_WithEmptyActions_ThrowsArgumentException()
    {
        var act = () => new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), Array.Empty<JourneyAction>());
        act.Should().Throw<ArgumentException>().WithMessage("*actions*");
    }

    [Fact]
    public void Constructor_WithDuplicateStepOrder_ThrowsArgumentException()
    {
        var actions = new[] { CreateAction(1), CreateAction(1) };
        var act = () => new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), actions);
        act.Should().Throw<ArgumentException>().WithMessage("*Duplicate step order*");
    }

    [Fact]
    public void Constructor_WithNonContiguousStepOrder_ThrowsArgumentException()
    {
        var actions = new[] { CreateAction(1), CreateAction(3) };
        var act = () => new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), actions);
        act.Should().Throw<ArgumentException>().WithMessage("* contiguous *");
    }

    [Fact]
    public void Update_WhenActive_ThrowsBadRequestException()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);
        journey.Activate();

        var act = () => journey.Update("Updated Name", CreateTrigger(), [CreateAction(1)]);
        act.Should().Throw<BadRequestException>().WithMessage("*Pause the journey before updating*");
    }

    [Fact]
    public void Update_WhenPausedOrDraft_UpdatesJourneyNameAndActions()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);
        var newTrigger = CreateTrigger();
        var newActions = new[] { CreateAction(1, "New Subject") };

        journey.Update("Updated Name", newTrigger, newActions);

        journey.Name.Should().Be("Updated Name");
        journey.TriggerDefinition.Should().Be(newTrigger);
        journey.Actions.Should().ContainSingle().Which.Subject.Should().Be("New Subject");
        journey.DomainEvents.Should().Contain(e => e is AutomationJourneyUpdatedDomainEvent);
    }

    [Fact]
    public void Activate_WhenInactive_TransitionsToActiveAndRaisesEvent()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);

        journey.Activate();

        journey.Status.Should().Be(JourneyStatus.Active);
        journey.DomainEvents.Should().Contain(e => e is AutomationJourneyActivatedDomainEvent);
    }

    [Fact]
    public void Activate_WhenAlreadyActive_ThrowsBadRequestException()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);
        journey.Activate();

        var act = () => journey.Activate();
        act.Should().Throw<BadRequestException>().WithMessage("*already active*");
    }

    [Fact]
    public void Pause_WhenActive_TransitionsToPausedAndRaisesEvent()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);
        journey.Activate();

        journey.Pause();

        journey.Status.Should().Be(JourneyStatus.Paused);
        journey.DomainEvents.Should().Contain(e => e is AutomationJourneyPausedDomainEvent);
    }

    [Fact]
    public void Pause_WhenInactive_ThrowsBadRequestException()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);

        var act = () => journey.Pause();
        act.Should().Throw<BadRequestException>().WithMessage("*Only active journeys can be paused*");
    }

    [Fact]
    public void CreateJourneyInstance_WhenInactive_ThrowsBadRequestException()
    {
        var tenantId = Guid.NewGuid();
        var journey = new AutomationJourney(tenantId, "Test", CreateTrigger(), [CreateAction(1)]);
        var contactEvent = CreateContactCreatedEvent(tenantId, Guid.NewGuid());

        var act = () => journey.CreateJourneyInstance(contactEvent);
        act.Should().Throw<BadRequestException>().WithMessage("*Only active journeys can create*");
    }

    [Fact]
    public void CreateJourneyInstance_WhenDifferentTenant_ThrowsBadRequestException()
    {
        var journey = new AutomationJourney(Guid.NewGuid(), "Test", CreateTrigger(), [CreateAction(1)]);
        journey.Activate();
        var contactEvent = CreateContactCreatedEvent(Guid.NewGuid(), Guid.NewGuid());

        var act = () => journey.CreateJourneyInstance(contactEvent);
        act.Should().Throw<BadRequestException>().WithMessage("*Contact tenant does not match*");
    }

    [Fact]
    public void CreateJourneyInstance_WhenActive_ReturnsJourneyInstanceAndRaisesEvents()
    {
        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var journey = new AutomationJourney(tenantId, "Test", CreateTrigger(segmentId), [CreateAction(1)]);
        journey.Activate();

        var contactId = Guid.NewGuid();
        var contactEvent = CreateContactCreatedEvent(tenantId, contactId, "email@test.com", "John", "Doe");

        var instance = journey.CreateJourneyInstance(contactEvent);

        instance.TenantId.Should().Be(tenantId);
        instance.JourneyId.Should().Be(journey.Id);
        instance.ContactId.Should().Be(contactId);
        instance.ContactEmail.Should().Be("email@test.com");
        instance.ContactFirstName.Should().Be("John");
        instance.ContactLastName.Should().Be("Doe");
        instance.Status.Should().Be(JourneyInstanceStatus.EmailTriggered);

        instance.DomainEvents.Should().Contain(e => e is JourneyInstanceCreatedDomainEvent);
        instance.DomainEvents.Should().Contain(e => e is JourneyEmailTriggeredEvent);
    }

    [Fact]
    public void CreateJourneyInstance_WithContactUpdatedEvent_ReturnsJourneyInstanceAndRaisesEvents()
    {
        var tenantId = Guid.NewGuid();
        var segmentId = Guid.NewGuid();
        var journey = new AutomationJourney(tenantId, "Test", CreateTrigger(segmentId), [CreateAction(1)]);
        journey.Activate();

        var contactId = Guid.NewGuid();
        var contactEvent = CreateContactUpdatedEvent(tenantId, contactId, "email2@test.com", "Jane", "Doe");

        var instance = journey.CreateJourneyInstance(contactEvent);

        instance.TenantId.Should().Be(tenantId);
        instance.JourneyId.Should().Be(journey.Id);
        instance.ContactId.Should().Be(contactId);
        instance.ContactEmail.Should().Be("email2@test.com");
        instance.ContactFirstName.Should().Be("Jane");
        instance.ContactLastName.Should().Be("Doe");
        instance.Status.Should().Be(JourneyInstanceStatus.EmailTriggered);

        instance.DomainEvents.Should().Contain(e => e is JourneyInstanceCreatedDomainEvent);
        instance.DomainEvents.Should().Contain(e => e is JourneyEmailTriggeredEvent);
    }
}
