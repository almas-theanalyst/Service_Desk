namespace AMS.Api.Modules.Assets.Domain;

/// <summary>What kind of value a custom field holds.</summary>
public enum CustomFieldType
{
    Text = 0,
    Number = 1,
    Percentage = 2,
    Date = 3,
    Boolean = 4,
    Dropdown = 5,
}

/// <summary>
/// A field an administrator defined for one asset category.
/// </summary>
/// <remarks>
/// The metadata-driven half of the asset form: a laptop needs battery health and
/// a charger serial, a server needs a rack position, and neither belongs as a
/// column on every asset row. Validation rules are stored here and enforced in
/// the application layer — SQL holds the rule, it does not apply it.
/// </remarks>
public sealed class CustomFieldDefinition
{
    public int Id { get; set; }

    public int AssetCategoryId { get; set; }

    public AssetCategory? AssetCategory { get; set; }

    /// <summary>Stable key used by integrations, e.g. <c>battery_health</c>. Never renamed.</summary>
    public string FieldName { get; set; } = string.Empty;

    /// <summary>What a person sees on the form.</summary>
    public string DisplayLabel { get; set; } = string.Empty;

    public CustomFieldType FieldType { get; set; }

    public bool IsRequired { get; set; }

    /// <summary>Bounds for Number and Percentage. Decimal, because these are compared, not displayed.</summary>
    public decimal? MinValue { get; set; }

    public decimal? MaxValue { get; set; }

    /// <summary>Optional pattern for Text. Applied with a timeout — a user-supplied regex can hang.</summary>
    public string? ValidationRegex { get; set; }

    public string? DefaultValue { get; set; }

    public int DisplayOrder { get; set; }

    /// <summary>Retired rather than deleted once values exist against it.</summary>
    public bool IsActive { get; set; } = true;

    public ICollection<CustomFieldOption> Options { get; } = [];
}

/// <summary>One choice in a Dropdown field's list.</summary>
/// <remarks>Retired with <see cref="IsActive"/>; deleting one orphans every value that picked it.</remarks>
public sealed class CustomFieldOption
{
    public int Id { get; set; }

    public int CustomFieldDefinitionId { get; set; }

    public CustomFieldDefinition? Definition { get; set; }

    public string OptionValue { get; set; } = string.Empty;

    public int DisplayOrder { get; set; }

    public bool IsActive { get; set; } = true;
}

/// <summary>
/// One field's value on one asset.
/// </summary>
/// <remarks>
/// Stored twice on purpose: <see cref="Value"/> is the canonical text every
/// screen renders, and the typed slots are what reports filter and sort on.
/// "Battery health under 80%" is a numeric comparison, and doing it against text
/// either fails or — worse — succeeds lexically and puts 9% above 80%.
/// </remarks>
public sealed class AssetCustomValue
{
    public int Id { get; set; }

    public int AssetId { get; set; }

    public Asset? Asset { get; set; }

    public int CustomFieldDefinitionId { get; set; }

    public CustomFieldDefinition? Definition { get; set; }

    /// <summary>Canonical text form. Always populated, whatever the type.</summary>
    public string? Value { get; set; }

    /// <summary>Filled for Number and Percentage. Four decimal places — percentages carry fractions.</summary>
    public decimal? ValueNumber { get; set; }

    /// <summary>Filled for Date.</summary>
    public DateOnly? ValueDate { get; set; }

    /// <summary>Filled for Dropdown, pointing at the chosen option.</summary>
    public int? OptionId { get; set; }

    public CustomFieldOption? Option { get; set; }

    public DateTime UpdatedOnUtc { get; set; }

    public string? UpdatedBy { get; set; }
}
