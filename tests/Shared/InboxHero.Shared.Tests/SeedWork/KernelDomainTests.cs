using System.Text.Json;

using FluentAssertions;

using InboxHero.Shared.Kernel.Results;
using InboxHero.Shared.Kernel.SeedWork;
using InboxHero.Shared.Kernel.Serialization;

using Xunit;

namespace InboxHero.Shared.Tests.SeedWork;

public sealed class KernelDomainTests
{
    [Fact]
    public void Entity_AndHasDomainEventsBase_TrackAndClearEvents()
    {
        var entity = new SampleEntity { TenantId = Guid.NewGuid() };
        var evt = new SampleDomainEvent();

        entity.Id.Should().NotBeEmpty();
        entity.Type.Should().Be(nameof(SampleEntity));
        entity.Add(evt);
        entity.DomainEvents.Should().ContainSingle().Which.Should().BeSameAs(evt);

        entity.ClearDomainEvents();
        entity.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void ValueObject_EqualityAndOperators_HandleNullsSameTypeAndDifferentTypes()
    {
        var a = new SampleCode("ABC");
        var b = new SampleCode("ABC");
        var c = new SampleCode("XYZ");
        var otherType = new OtherCode("ABC");
        SampleCode? nullLeft = null;
        SampleCode? nullRight = null;

        (nullLeft == nullRight).Should().BeTrue();
        (nullLeft == a).Should().BeFalse();
        (a == nullRight).Should().BeFalse();
        (a == b).Should().BeTrue();
        (a != c).Should().BeTrue();
        object boxedB = b;
        object? boxedNull = null;
        a.Equals(boxedB).Should().BeTrue();
        a.Equals(boxedNull).Should().BeFalse();
        a.Equals(otherType).Should().BeFalse();
        a.GetHashCode().Should().Be(b.GetHashCode());
    }

    [Fact]
    public void ValueObjectJsonConverterFactory_HandlesSerializationNullAndNonValueObjects()
    {
        var factory = new ValueObjectJsonConverterFactory();
        var options = new JsonSerializerOptions();
        options.Converters.Add(factory);

        factory.CanConvert(typeof(SampleCode)).Should().BeTrue();
        factory.CanConvert(typeof(string)).Should().BeFalse();
        factory.CanConvert(typeof(ValueObject)).Should().BeFalse();

        var code = new SampleCode("HERO-1");
        var json = JsonSerializer.Serialize(code, options);
        json.Should().Be("\"HERO-1\"");

        var roundTripped = JsonSerializer.Deserialize<SampleCode>(json, options);
        roundTripped.Should().Be(code);

        var nullDeserialized = JsonSerializer.Deserialize<SampleCode>("null", options);
        nullDeserialized.Should().BeNull();
    }

    [Fact]
    public void PaginatedResult_ComputesTotalPagesAndFlags()
    {
        var result = PaginatedResult<string>.Create(["a", "b"], page: 2, pageSize: 10, totalCount: 25);
        var empty = PaginatedResult<string>.Empty(page: 1, pageSize: 10);

        result.Items.Should().HaveCount(2);
        result.TotalCount.Should().Be(25);
        result.Page.Should().Be(2);
        result.PageSize.Should().Be(10);
        result.TotalPages.Should().Be(3);
        result.HasPreviousPage.Should().BeTrue();
        result.HasNextPage.Should().BeTrue();

        empty.Items.Should().BeEmpty();
        empty.TotalPages.Should().Be(0);
        empty.HasPreviousPage.Should().BeFalse();
        empty.HasNextPage.Should().BeFalse();
    }

    private sealed record SampleDomainEvent : DomainEvent;

    private sealed class SampleEntity : AuditableEntity
    {
        public void Add(DomainEvent domainEvent) => AddDomainEvent(domainEvent);
    }

    private sealed class SampleCode(string value) : ValueObject
    {
        public string Value { get; } = value;

        protected override IEnumerable<object> GetEqualityComponents()
        {
            yield return Value;
        }
    }

    private sealed class OtherCode(string value) : ValueObject
    {
        public string Value { get; } = value;

        protected override IEnumerable<object> GetEqualityComponents()
        {
            yield return Value;
        }
    }
}
