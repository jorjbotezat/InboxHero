using FluentAssertions;

using InboxHero.SegmentationService.Domain;
using InboxHero.SegmentationService.Events;

using Xunit;

namespace InboxHero.SegmentationService.Tests.Domain;

public sealed class SegmentTests
{
    [Fact]
    public void Constructor_InitializesPropertiesAndRaisesCreatedEvent()
    {
        var tenantId = Guid.NewGuid();
        var criteria = new Criteria("email", "@acme.com", CriteriaOperation.Contains);

        var segment = new Segment(tenantId, "Acme Users", criteria);

        segment.TenantId.Should().Be(tenantId);
        segment.Name.Should().Be("Acme Users");
        segment.Criteria.Should().BeSameAs(criteria);
        segment.ContactCount.Should().Be(0);
        segment.ContactCountUpdatedAt.Should().BeNull();
        segment.DomainEvents.Should().ContainSingle(e => e is SegmentCreatedDomainEvent);
    }

    [Fact]
    public void Update_ChangesNameAndCriteria_AndRaisesUpdatedEvent()
    {
        var segment = new Segment(Guid.NewGuid(), "Old", new Criteria("company", "OldCo", CriteriaOperation.Equals));
        segment.ClearDomainEvents();

        var updatedCriteria = new Criteria("company", "NewCo", CriteriaOperation.Equals);
        segment.Update("New", updatedCriteria);

        segment.Name.Should().Be("New");
        segment.Criteria.Should().BeSameAs(updatedCriteria);
        segment.LastModifiedAt.Should().NotBeNull();
        segment.DomainEvents.Should().ContainSingle(e => e is SegmentUpdatedDomainEvent);
    }

    [Fact]
    public void SetContactCount_ClampsNegativeToZero_AndSetsTimestamp()
    {
        var segment = new Segment(Guid.NewGuid(), "VIP", new Criteria("email", "a@b.com", CriteriaOperation.Equals));

        segment.SetContactCount(-5);
        segment.ContactCount.Should().Be(0);
        segment.ContactCountUpdatedAt.Should().NotBeNull();

        segment.SetContactCount(250);
        segment.ContactCount.Should().Be(250);
    }

    [Fact]
    public void Criteria_IsLeaf_ReflectsSubCriteriaPresence()
    {
        var leaf = new Criteria("email", "x@y.com", CriteriaOperation.Equals);
        var emptyGroup = new Criteria(segmentOperation: SegmentOperation.And, subCriteria: []);
        var group = new Criteria(segmentOperation: SegmentOperation.And, subCriteria: [leaf]);

        leaf.IsLeaf.Should().BeTrue();
        emptyGroup.IsLeaf.Should().BeTrue();
        group.IsLeaf.Should().BeFalse();
    }
}
