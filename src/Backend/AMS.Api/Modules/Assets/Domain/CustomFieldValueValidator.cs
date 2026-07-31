using System.Globalization;
using System.Text.RegularExpressions;

namespace AMS.Api.Modules.Assets.Domain;

/// <summary>A validated value, ready to store in the canonical and typed columns.</summary>
public sealed record CustomValueResult(
    string? Value,
    decimal? ValueNumber,
    DateOnly? ValueDate,
    int? OptionId);

/// <summary>Why one field's value was rejected. The field name is what the form highlights.</summary>
public sealed record CustomFieldError(string FieldName, string Message);

/// <summary>
/// Applies a custom field's rules to an incoming value.
/// </summary>
/// <remarks>
/// The rules live in the database; applying them is this class's job, per the
/// modules doc — SQL stores the constraint, the application enforces it. Kept a
/// pure function over already-loaded metadata so the part that has to be
/// provably right can be tested without a database, a clock or a request.
/// <para>
/// Every parse is <see cref="CultureInfo.InvariantCulture"/>. A percentage typed
/// as "12,5" in a German locale must not silently become 125.
/// </para>
/// </remarks>
public static class CustomFieldValueValidator
{
    /// <summary>
    /// Ceiling on a single regex evaluation. Patterns are administrator-supplied
    /// and a catastrophically backtracking one would otherwise hang the request
    /// thread rather than fail it.
    /// </summary>
    private static readonly TimeSpan RegexTimeout = TimeSpan.FromMilliseconds(100);

    /// <summary>Accepted spellings of true and false, so a form and an agent can both post.</summary>
    private static readonly HashSet<string> TrueValues =
        new(StringComparer.OrdinalIgnoreCase) { "true", "yes", "1", "y" };

    private static readonly HashSet<string> FalseValues =
        new(StringComparer.OrdinalIgnoreCase) { "false", "no", "0", "n" };

    /// <summary>
    /// Validates one value against its definition.
    /// </summary>
    /// <param name="definition">The field, with its options loaded when it is a Dropdown.</param>
    /// <param name="raw">What the caller sent. Null or blank means "not supplied".</param>
    /// <param name="result">The coerced value when validation passed.</param>
    /// <param name="error">Why it failed, otherwise null.</param>
    public static bool TryValidate(
        CustomFieldDefinition definition,
        string? raw,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        ArgumentNullException.ThrowIfNull(definition);

        result = new CustomValueResult(null, null, null, null);
        error = null;

        string? trimmed = string.IsNullOrWhiteSpace(raw) ? null : raw.Trim();

        if (trimmed is null)
        {
            if (definition.IsRequired)
            {
                error = new CustomFieldError(definition.FieldName, $"{definition.DisplayLabel} is required.");
                return false;
            }

            // Not supplied and not required: a cleared value, stored as null
            // rather than as an empty string, so "unset" and "set to nothing"
            // do not become two different things a report has to know about.
            return true;
        }

        return definition.FieldType switch
        {
            CustomFieldType.Text => ValidateText(definition, trimmed, out result, out error),
            CustomFieldType.Number => ValidateNumber(definition, trimmed, isPercentage: false, out result, out error),
            CustomFieldType.Percentage => ValidateNumber(definition, trimmed, isPercentage: true, out result, out error),
            CustomFieldType.Date => ValidateDate(definition, trimmed, out result, out error),
            CustomFieldType.Boolean => ValidateBoolean(definition, trimmed, out result, out error),
            CustomFieldType.Dropdown => ValidateDropdown(definition, trimmed, out result, out error),
            _ => Fail(definition, "has an unrecognised field type.", out result, out error),
        };
    }

    private static bool ValidateText(
        CustomFieldDefinition definition,
        string value,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        result = new CustomValueResult(value, null, null, null);
        error = null;

        if (string.IsNullOrWhiteSpace(definition.ValidationRegex))
        {
            return true;
        }

        try
        {
            if (!Regex.IsMatch(value, definition.ValidationRegex, RegexOptions.None, RegexTimeout))
            {
                return Fail(definition, "is not in the expected format.", out result, out error);
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // The pattern, not the value, is the problem. Say so rather than
            // blaming what the user typed.
            return Fail(definition, "has a validation pattern that took too long to evaluate.", out result, out error);
        }
        catch (ArgumentException)
        {
            return Fail(definition, "has an invalid validation pattern configured.", out result, out error);
        }

        return true;
    }

    private static bool ValidateNumber(
        CustomFieldDefinition definition,
        string value,
        bool isPercentage,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        if (!decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal parsed))
        {
            return Fail(definition, "must be a number.", out result, out error);
        }

        if (definition.MinValue is { } min && parsed < min)
        {
            return Fail(
                definition,
                $"must be {min.ToString(CultureInfo.InvariantCulture)} or more.",
                out result,
                out error);
        }

        if (definition.MaxValue is { } max && parsed > max)
        {
            return Fail(
                definition,
                $"must be {max.ToString(CultureInfo.InvariantCulture)} or less.",
                out result,
                out error);
        }

        // A percentage outside 0–100 is a unit mistake, not a value. Bounded
        // even when the definition set no explicit range, because the type
        // itself carries the constraint.
        if (isPercentage && parsed is < 0 or > 100)
        {
            return Fail(definition, "must be between 0 and 100.", out result, out error);
        }

        result = new CustomValueResult(parsed.ToString(CultureInfo.InvariantCulture), parsed, null, null);
        error = null;

        return true;
    }

    private static bool ValidateDate(
        CustomFieldDefinition definition,
        string value,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        if (!DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            return Fail(definition, "must be a date in yyyy-MM-dd form.", out result, out error);
        }

        result = new CustomValueResult(parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), null, parsed, null);
        error = null;

        return true;
    }

    private static bool ValidateBoolean(
        CustomFieldDefinition definition,
        string value,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        bool? parsed = TrueValues.Contains(value) ? true
            : FalseValues.Contains(value) ? false
            : null;

        if (parsed is null)
        {
            return Fail(definition, "must be true or false.", out result, out error);
        }

        // Canonicalised on the way in, so a report grouping by this value sees
        // one spelling rather than four.
        result = new CustomValueResult(
            parsed.Value ? "true" : "false",
            null,
            null,
            null);

        error = null;

        return true;
    }

    private static bool ValidateDropdown(
        CustomFieldDefinition definition,
        string value,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        CustomFieldOption? option = definition.Options
            .FirstOrDefault(candidate => string.Equals(candidate.OptionValue, value, StringComparison.OrdinalIgnoreCase));

        if (option is null)
        {
            return Fail(definition, "is not one of the available options.", out result, out error);
        }

        if (!option.IsActive)
        {
            // Retired options stay readable on existing assets but cannot be
            // chosen again — that is the whole point of retiring rather than
            // deleting them.
            return Fail(definition, $"cannot be set to '{option.OptionValue}' — that option has been retired.", out result, out error);
        }

        result = new CustomValueResult(option.OptionValue, null, null, option.Id);
        error = null;

        return true;
    }

    private static bool Fail(
        CustomFieldDefinition definition,
        string message,
        out CustomValueResult result,
        out CustomFieldError? error)
    {
        result = new CustomValueResult(null, null, null, null);
        error = new CustomFieldError(definition.FieldName, $"{definition.DisplayLabel} {message}");

        return false;
    }
}
