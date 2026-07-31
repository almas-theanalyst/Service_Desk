using System.Globalization;
using AMS.Api.Modules.Assets.Domain;
using Shouldly;

namespace AMS.UnitTests.Assets;

/// <summary>
/// The app-layer rule engine for custom fields.
/// </summary>
/// <remarks>
/// The modules doc puts enforcement here rather than in SQL, which makes this
/// class the only thing standing between a form and a column. Both halves matter
/// equally: a value wrongly rejected is a field nobody can fill in, and a value
/// wrongly accepted is a percentage of 5000 sitting in a report.
/// </remarks>
public sealed class CustomFieldValueValidatorTests
{
    [Fact]
    public void Text_WithinNoConstraints_IsAccepted()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text);

        bool ok = CustomFieldValueValidator.TryValidate(definition, "CHG-99120", out CustomValueResult result, out _);

        ok.ShouldBeTrue();
        result.Value.ShouldBe("CHG-99120");
        result.ValueNumber.ShouldBeNull();
    }

    [Fact]
    public void Text_IsTrimmed()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text);

        CustomFieldValueValidator.TryValidate(definition, "   spaced   ", out CustomValueResult result, out _);

        result.Value.ShouldBe("spaced");
    }

    [Fact]
    public void Required_WhenBlank_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text, required: true);

        bool ok = CustomFieldValueValidator.TryValidate(definition, "   ", out _, out CustomFieldError? error);

        ok.ShouldBeFalse();
        error.ShouldNotBeNull();
        error.FieldName.ShouldBe(definition.FieldName);
    }

    [Fact]
    public void Optional_WhenBlank_IsAcceptedAsCleared()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text);

        bool ok = CustomFieldValueValidator.TryValidate(definition, null, out CustomValueResult result, out _);

        ok.ShouldBeTrue();

        // Null, not empty string. "Never set" and "set to nothing" must not
        // become two states a report has to distinguish.
        result.Value.ShouldBeNull();
    }

    [Fact]
    public void Text_FailingItsRegex_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text);
        definition.ValidationRegex = "^[A-Z]{3}-[0-9]{4}$";

        CustomFieldValueValidator.TryValidate(definition, "nope", out _, out CustomFieldError? error).ShouldBeFalse();
        error.ShouldNotBeNull();

        CustomFieldValueValidator.TryValidate(definition, "ABC-1234", out _, out _).ShouldBeTrue();
    }

    [Fact]
    public void Text_WithAnInvalidRegexConfigured_BlamesThePatternNotTheValue()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Text);
        definition.ValidationRegex = "([unclosed";

        bool ok = CustomFieldValueValidator.TryValidate(definition, "anything", out _, out CustomFieldError? error);

        ok.ShouldBeFalse();
        error!.Message.ShouldContain("validation pattern");
    }

    [Theory]
    [InlineData("42", 42)]
    [InlineData("-7", -7)]
    [InlineData("12.5", 12.5)]
    [InlineData("0", 0)]
    public void Number_IsParsedIntoTheTypedColumn(string raw, double expected)
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Number);

        bool ok = CustomFieldValueValidator.TryValidate(definition, raw, out CustomValueResult result, out _);

        ok.ShouldBeTrue();

        // The typed slot is what a report filters on. Text alone would sort 9
        // above 80.
        result.ValueNumber.ShouldBe((decimal)expected);
    }

    [Fact]
    public void Number_UnderAGermanCulture_StillParsesInvariantly()
    {
        CultureInfo original = CultureInfo.CurrentCulture;

        try
        {
            // A comma is a thousands separator here, not a decimal point. If the
            // parse followed the ambient culture, "12.5" would become 125 on a
            // German server and nobody would see it happen.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            CustomFieldDefinition definition = Field(CustomFieldType.Number);

            CustomFieldValueValidator.TryValidate(definition, "12.5", out CustomValueResult result, out _);

            result.ValueNumber.ShouldBe(12.5m);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Number_ThatIsNotANumber_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Number);

        CustomFieldValueValidator.TryValidate(definition, "sixteen", out _, out CustomFieldError? error).ShouldBeFalse();
        error.ShouldNotBeNull();
    }

    [Fact]
    public void Number_BelowTheMinimum_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Number);
        definition.MinValue = 10m;

        CustomFieldValueValidator.TryValidate(definition, "9.99", out _, out _).ShouldBeFalse();
        CustomFieldValueValidator.TryValidate(definition, "10", out _, out _).ShouldBeTrue();
    }

    [Fact]
    public void Number_AboveTheMaximum_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Number);
        definition.MaxValue = 100m;

        CustomFieldValueValidator.TryValidate(definition, "100", out _, out _).ShouldBeTrue();
        CustomFieldValueValidator.TryValidate(definition, "100.01", out _, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("100.01")]
    [InlineData("5000")]
    public void Percentage_OutsideZeroToHundred_IsRejectedEvenWithoutAnExplicitRange(string raw)
    {
        // The type carries the constraint. A battery health of 5000 is a unit
        // mistake, and accepting it puts nonsense in the fleet report.
        CustomFieldDefinition definition = Field(CustomFieldType.Percentage);

        CustomFieldValueValidator.TryValidate(definition, raw, out _, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("87.5")]
    [InlineData("100")]
    public void Percentage_WithinRange_IsAccepted(string raw)
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Percentage);

        CustomFieldValueValidator.TryValidate(definition, raw, out CustomValueResult result, out _).ShouldBeTrue();
        result.ValueNumber.ShouldNotBeNull();
    }

    [Fact]
    public void Date_IsParsedAndCanonicalised()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Date);

        bool ok = CustomFieldValueValidator.TryValidate(definition, "2026-07-31", out CustomValueResult result, out _);

        ok.ShouldBeTrue();
        result.ValueDate.ShouldBe(new DateOnly(2026, 7, 31));
        result.Value.ShouldBe("2026-07-31");
    }

    [Fact]
    public void Date_ThatIsNotADate_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Date);

        CustomFieldValueValidator.TryValidate(definition, "next tuesday", out _, out _).ShouldBeFalse();
    }

    [Theory]
    [InlineData("true")]
    [InlineData("TRUE")]
    [InlineData("Yes")]
    [InlineData("1")]
    [InlineData("y")]
    public void Boolean_AcceptsTheSpellingsPeopleAndMachinesActuallySend(string raw)
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Boolean);

        CustomFieldValueValidator.TryValidate(definition, raw, out CustomValueResult result, out _).ShouldBeTrue();

        // Canonicalised, so grouping by this value sees one spelling not five.
        result.Value.ShouldBe("true");
    }

    [Theory]
    [InlineData("false")]
    [InlineData("No")]
    [InlineData("0")]
    public void Boolean_CanonicalisesFalseToo(string raw)
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Boolean);

        CustomFieldValueValidator.TryValidate(definition, raw, out CustomValueResult result, out _).ShouldBeTrue();
        result.Value.ShouldBe("false");
    }

    [Fact]
    public void Boolean_WithSomethingElse_IsRejected()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Boolean);

        CustomFieldValueValidator.TryValidate(definition, "maybe", out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void Dropdown_WithAnActiveOption_StoresTheOptionId()
    {
        CustomFieldDefinition definition = Dropdown();

        bool ok = CustomFieldValueValidator.TryValidate(definition, "Li-ion", out CustomValueResult result, out _);

        ok.ShouldBeTrue();
        result.OptionId.ShouldBe(1);
        result.Value.ShouldBe("Li-ion");
    }

    [Fact]
    public void Dropdown_MatchesCaseInsensitivelyButStoresTheCanonicalSpelling()
    {
        CustomFieldDefinition definition = Dropdown();

        CustomFieldValueValidator.TryValidate(definition, "li-ion", out CustomValueResult result, out _).ShouldBeTrue();

        result.Value.ShouldBe("Li-ion");
    }

    [Fact]
    public void Dropdown_WithAnUnknownOption_IsRejected()
    {
        CustomFieldDefinition definition = Dropdown();

        CustomFieldValueValidator.TryValidate(definition, "Plutonium", out _, out _).ShouldBeFalse();
    }

    [Fact]
    public void Dropdown_WithARetiredOption_IsRejected()
    {
        // Retired options stay readable on assets that already chose them, and
        // cannot be chosen again. That is the entire difference between retiring
        // and deleting.
        CustomFieldDefinition definition = Dropdown();

        bool ok = CustomFieldValueValidator.TryValidate(definition, "NiMH", out _, out CustomFieldError? error);

        ok.ShouldBeFalse();
        error!.Message.ShouldContain("retired");
    }

    private static CustomFieldDefinition Field(CustomFieldType type, bool required = false) => new()
    {
        Id = 1,
        AssetCategoryId = 1,
        FieldName = "test_field",
        DisplayLabel = "Test field",
        FieldType = type,
        IsRequired = required,
    };

    private static CustomFieldDefinition Dropdown()
    {
        CustomFieldDefinition definition = Field(CustomFieldType.Dropdown);

        definition.Options.Add(new CustomFieldOption { Id = 1, OptionValue = "Li-ion", IsActive = true });
        definition.Options.Add(new CustomFieldOption { Id = 2, OptionValue = "NiMH", IsActive = false });

        return definition;
    }
}
