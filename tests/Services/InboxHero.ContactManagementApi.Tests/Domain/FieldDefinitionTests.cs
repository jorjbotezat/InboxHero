namespace InboxHero.ContactManagementApi.Tests.Domain;

public class FieldDefinitionTests
{
    // ── Constructor invariants ─────────────────────────────────────────────

    [Fact]
    public void Constructor_ValidName_CreatesSuccessfully()
    {
        var fd = new FieldDefinition("FirstName", FieldType.Text, isRequired: false);

        fd.Name.Should().Be("FirstName");
        fd.Type.Should().Be(FieldType.Text);
        fd.IsRequired.Should().BeFalse();
    }

    [Fact]
    public void Constructor_NameWithUnderscoreAndDigits_CreatesSuccessfully()
    {
        var fd = new FieldDefinition("field_1", FieldType.Integer, isRequired: true);

        fd.Name.Should().Be("field_1");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Constructor_EmptyOrWhitespaceName_ThrowsArgumentException(string name)
    {
        var act = () => new FieldDefinition(name, FieldType.Text, isRequired: false);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(name));
    }

    [Theory]
    [InlineData("1field")]
    [InlineData("9abc")]
    public void Constructor_NameStartingWithDigit_ThrowsArgumentException(string name)
    {
        var act = () => new FieldDefinition(name, FieldType.Text, isRequired: false);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(name));
    }

    [Theory]
    [InlineData("field name")]      // space
    [InlineData("field-name")]      // dash
    [InlineData("field.name")]      // dot
    [InlineData("field@name")]      // at-sign
    public void Constructor_NameWithSpecialCharacters_ThrowsArgumentException(string name)
    {
        var act = () => new FieldDefinition(name, FieldType.Text, isRequired: false);

        act.Should().Throw<ArgumentException>().WithParameterName(nameof(name));
    }

    [Fact]
    public void Constructor_NameExceedingMaxLength_ThrowsArgumentException()
    {
        var tooLong = new string('a', 51);

        var act = () => new FieldDefinition(tooLong, FieldType.Text, isRequired: false);

        act.Should().Throw<ArgumentException>().WithParameterName("name");
    }

    [Fact]
    public void Constructor_NameAtMaxLength_CreatesSuccessfully()
    {
        var exactly50 = new string('a', 50);

        var fd = new FieldDefinition(exactly50, FieldType.Text, isRequired: false);

        fd.Name.Should().Be(exactly50);
    }

    [Fact]
    public void Constructor_StoresValidationRegexAndErrorMessage()
    {
        var fd = new FieldDefinition("Code", FieldType.Text, isRequired: true,
            validationRegex: @"^\d{4}$", errorMessage: "Must be 4 digits.");

        fd.ValidationRegex.Should().Be(@"^\d{4}$");
        fd.ErrorMessage.Should().Be("Must be 4 digits.");
    }

    // ── Validate() ────────────────────────────────────────────────────────

    [Fact]
    public void Validate_RequiredFieldWithValue_ReturnsTrue()
    {
        var fd = new FieldDefinition("Age", FieldType.Integer, isRequired: true);

        var result = fd.Validate("42", out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public void Validate_RequiredFieldWithNullValue_ReturnsFalse()
    {
        var fd = new FieldDefinition("Age", FieldType.Integer, isRequired: true);

        var result = fd.Validate(null, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Validate_RequiredFieldWithEmptyString_ReturnsFalse()
    {
        var fd = new FieldDefinition("Age", FieldType.Integer, isRequired: true);

        var result = fd.Validate(string.Empty, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Validate_RequiredFieldWithWhitespace_ReturnsFalse()
    {
        var fd = new FieldDefinition("Age", FieldType.Integer, isRequired: true);

        var result = fd.Validate("   ", out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Validate_OptionalFieldWithNullValue_ReturnsTrue()
    {
        var fd = new FieldDefinition("Nickname", FieldType.Text, isRequired: false);

        var result = fd.Validate(null, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public void Validate_FieldWithMatchingRegex_ReturnsTrue()
    {
        var fd = new FieldDefinition("PostalCode", FieldType.Text, isRequired: false,
            validationRegex: @"^\d{5}$");

        var result = fd.Validate("12345", out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public void Validate_FieldWithNonMatchingRegex_ReturnsFalse()
    {
        var fd = new FieldDefinition("PostalCode", FieldType.Text, isRequired: false,
            validationRegex: @"^\d{5}$");

        var result = fd.Validate("ABCDE", out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Validate_FieldWithNonMatchingRegex_UsesCustomErrorMessage()
    {
        const string customMessage = "Must be exactly 5 digits.";
        var fd = new FieldDefinition("PostalCode", FieldType.Text, isRequired: false,
            validationRegex: @"^\d{5}$", errorMessage: customMessage);

        fd.Validate("ABCDE", out var error);

        error.Should().Be(customMessage);
    }

    [Fact]
    public void Validate_RequiredFieldFailsWithCustomErrorMessage()
    {
        const string customMessage = "Age is mandatory.";
        var fd = new FieldDefinition("Age", FieldType.Integer, isRequired: true,
            errorMessage: customMessage);

        fd.Validate(null, out var error);

        error.Should().Be(customMessage);
    }

    [Fact]
    public void Validate_FieldWithNoRegex_AnyValueIsValid()
    {
        var fd = new FieldDefinition("Notes", FieldType.Text, isRequired: false);

        var result = fd.Validate("random !@#$%^ value", out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Fact]
    public void Validate_OptionalFieldWithNullAndRegex_SkipsRegexCheck()
    {
        // Null value on an optional field should skip regex validation entirely
        var fd = new FieldDefinition("Code", FieldType.Text, isRequired: false,
            validationRegex: @"^\d{4}$");

        var result = fd.Validate(null, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    // ── Type validation ───────────────────────────────────────────────────

    [Theory]
    [InlineData("0")]
    [InlineData("42")]
    [InlineData("-100")]
    [InlineData("9999999")]
    public void Validate_IntegerField_ValidIntegers_ReturnsTrue(string value)
    {
        var fd = new FieldDefinition("Score", FieldType.Integer, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("3.14")]
    [InlineData("1e5")]
    [InlineData("1,000")]
    [InlineData("hello")]
    [InlineData("12px")]
    public void Validate_IntegerField_NonIntegerStrings_ReturnsFalse(string value)
    {
        var fd = new FieldDefinition("Score", FieldType.Integer, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("42")]
    [InlineData("-3.14")]
    [InlineData("1e5")]
    [InlineData("1,000")]
    public void Validate_DoubleField_ValidNumericStrings_ReturnsTrue(string value)
    {
        var fd = new FieldDefinition("Score", FieldType.Double, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("hello")]
    [InlineData("true")]
    [InlineData("2024-01-01")]
    [InlineData("12px")]
    public void Validate_DoubleField_NonNumericStrings_ReturnsFalse(string value)
    {
        var fd = new FieldDefinition("Score", FieldType.Double, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("2024-01-15")]
    [InlineData("2024-01-15T10:30:00")]
    [InlineData("January 15, 2024")]
    public void Validate_DateField_ValidDates_ReturnsTrue(string value)
    {
        var fd = new FieldDefinition("BirthDate", FieldType.Date, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("not-a-date")]
    [InlineData("99/99/9999")]
    [InlineData("hello")]
    public void Validate_DateField_InvalidDates_ReturnsFalse(string value)
    {
        var fd = new FieldDefinition("BirthDate", FieldType.Date, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    [InlineData("True")]
    [InlineData("False")]
    [InlineData("TRUE")]
    public void Validate_BooleanField_ValidBooleans_ReturnsTrue(string value)
    {
        var fd = new FieldDefinition("IsSubscribed", FieldType.Boolean, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("yes")]
    [InlineData("no")]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("on")]
    public void Validate_BooleanField_NonBooleanStrings_ReturnsFalse(string value)
    {
        var fd = new FieldDefinition("IsSubscribed", FieldType.Boolean, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("https://example.com")]
    [InlineData("http://example.com/path?q=1")]
    [InlineData("https://sub.domain.co.uk")]
    public void Validate_UrlField_ValidUrls_ReturnsTrue(string value)
    {
        var fd = new FieldDefinition("Website", FieldType.Url, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeTrue();
        error.Should().BeNull();
    }

    [Theory]
    [InlineData("example.com")]
    [InlineData("ftp://example.com")]
    [InlineData("not a url")]
    [InlineData("/relative/path")]
    public void Validate_UrlField_InvalidUrls_ReturnsFalse(string value)
    {
        var fd = new FieldDefinition("Website", FieldType.Url, isRequired: false);

        var result = fd.Validate(value, out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public void Validate_TypeValidationFails_UsesCustomErrorMessage()
    {
        const string customMessage = "Must be an integer.";
        var fd = new FieldDefinition("Score", FieldType.Integer, isRequired: false,
            errorMessage: customMessage);

        fd.Validate("not-a-number", out var error);

        error.Should().Be(customMessage);
    }

    [Fact]
    public void Validate_DoubleTypePassesThenRegexFails_ReturnsRegexError()
    {
        // Double type passes, but regex restricts to positive integers only
        var fd = new FieldDefinition("Score", FieldType.Double, isRequired: false,
            validationRegex: @"^\d+$");

        var result = fd.Validate("3.14", out var error);

        result.Should().BeFalse();
        error.Should().NotBeNullOrEmpty();
    }
}
