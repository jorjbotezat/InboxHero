using FluentAssertions;
using InboxHero.Shared.Contracts.Contacts;
using InboxHero.Shared.Kernel.SeedWork;
using Xunit;

namespace InboxHero.Shared.Tests;

public class CSharp15ModernizationTests
{
    [Fact]
    public void Union_ResultType_ShouldPatternMatchCorrectly()
    {
        Result<int> successResult = new Success<int>(42);
        Result<int> failureResult = new Failure("Failed operation");

        var successMessage = successResult switch
        {
            Success<int> s => $"Value: {s.Value}",
            Failure f => $"Error: {f.Error}",
            null => "Null"
        };

        var failureMessage = failureResult switch
        {
            Success<int> s => $"Value: {s.Value}",
            Failure f => $"Error: {f.Error}",
            null => "Null"
        };

        successMessage.Should().Be("Value: 42");
        failureMessage.Should().Be("Error: Failed operation");
    }

    [Fact]
    public void ExtensionIndexer_OnContactCustomFieldsDocument_ShouldGetAndSetProperly()
    {
        var doc = new ContactCustomFieldsDocument();

        doc["country"].Should().BeNull();

        doc["country"] = "Germany";
        doc["country"].Should().Be("Germany");
        doc.Strings["country"].Should().Be("Germany");

        doc["country"] = null;
        doc["country"].Should().BeNull();
        doc.Strings.ContainsKey("country").Should().BeFalse();
    }

    [Fact]
    public void CollectionExpressionWithArguments_ShouldInitializeCorrectly()
    {
        HashSet<string> set = [with(StringComparer.OrdinalIgnoreCase), "Hello", "WORLD"];

        set.Contains("hello").Should().BeTrue();
        set.Contains("world").Should().BeTrue();
        set.Contains("HELLO").Should().BeTrue();

        List<string> list = [with(capacity: 100), "First", "Second"];
        list.Capacity.Should().BeGreaterThanOrEqualTo(100);
        list.Should().HaveCount(2);
    }
}
