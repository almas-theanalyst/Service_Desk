using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AMS.Api.Modules.SapSync.Domain;

/// <summary>
/// Reads OData v2's date format: <c>/Date(1698883200000)/</c>, optionally with a
/// trailing offset in minutes.
/// </summary>
/// <remarks>
/// SAP Gateway emits epoch milliseconds wrapped in a literal, not ISO 8601, and
/// <see cref="System.Text.Json"/> has no idea what to do with it. The offset
/// suffix appears on some services and not others, which is why it is optional
/// here rather than assumed absent.
/// <para>
/// Everything comes back as UTC. A timestamp read as <c>Unspecified</c> is the
/// bug that survives every test run on a machine set to UTC and then shifts
/// every acquisition date by five and a half hours in production.
/// </para>
/// </remarks>
internal sealed class ODataDateTimeConverter : JsonConverter<DateTime>
{
    private const string Prefix = "/Date(";
    private const string Suffix = ")/";

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        string? raw = reader.GetString();

        return Parse(raw)
            ?? throw new JsonException($"'{raw}' is not an OData v2 date.");
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        long milliseconds = new DateTimeOffset(DateTime.SpecifyKind(value, DateTimeKind.Utc))
            .ToUnixTimeMilliseconds();

        writer.WriteStringValue($"{Prefix}{milliseconds.ToString(CultureInfo.InvariantCulture)}{Suffix}");
    }

    /// <summary>Parses the literal, returning null when it is not one.</summary>
    public static DateTime? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)
            || !raw.StartsWith(Prefix, StringComparison.Ordinal)
            || !raw.EndsWith(Suffix, StringComparison.Ordinal))
        {
            return null;
        }

        string body = raw[Prefix.Length..^Suffix.Length];

        // The offset suffix — /Date(1698883200000+0330)/ — is a display hint.
        // The epoch part is already UTC, so the offset is read off and dropped
        // rather than applied; applying it double-shifts the value.
        int signIndex = body.IndexOfAny(['+', '-'], 1);

        if (signIndex > 0)
        {
            body = body[..signIndex];
        }

        return long.TryParse(body, NumberStyles.Integer, CultureInfo.InvariantCulture, out long milliseconds)
            ? DateTimeOffset.FromUnixTimeMilliseconds(milliseconds).UtcDateTime
            : null;
    }
}

/// <summary>Reads an optional OData v2 date.</summary>
internal sealed class ODataNullableDateTimeConverter : JsonConverter<DateTime?>
{
    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        string? raw = reader.GetString();

        // A present-but-unreadable date is an error, not a null. Reading it as
        // null would mean a gateway that started sending ISO 8601 silently
        // blanked every capitalisation date instead of failing the run.
        return ODataDateTimeConverter.Parse(raw)
            ?? throw new JsonException($"'{raw}' is not an OData v2 date.");
    }

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value is null)
        {
            writer.WriteNullValue();

            return;
        }

        new ODataDateTimeConverter().Write(writer, value.Value, options);
    }
}

/// <summary>
/// Reads OData v2 <c>Edm.Decimal</c>, which arrives as a JSON string.
/// </summary>
/// <remarks>
/// SAP quotes decimals deliberately: a currency amount that round-trips through
/// a JSON number is a currency amount that has been through a binary float.
/// Parsing is pinned to <see cref="CultureInfo.InvariantCulture"/> — on a host
/// set to a comma-decimal locale, <c>"1234.56"</c> parses as 123456 and the
/// asset register silently gains two orders of magnitude.
/// </remarks>
internal sealed class ODataDecimalConverter : JsonConverter<decimal>
{
    public override decimal Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        return reader.TokenType switch
        {
            JsonTokenType.Number => reader.GetDecimal(),
            JsonTokenType.String => decimal.Parse(
                reader.GetString() ?? string.Empty,
                NumberStyles.Number,
                CultureInfo.InvariantCulture),
            _ => throw new JsonException("Expected a decimal, quoted or otherwise."),
        };
    }

    public override void Write(Utf8JsonWriter writer, decimal value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>Reads an optional OData v2 decimal.</summary>
internal sealed class ODataNullableDecimalConverter : JsonConverter<decimal?>
{
    public override decimal? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
        {
            return null;
        }

        string? raw = reader.TokenType == JsonTokenType.String ? reader.GetString() : null;

        if (reader.TokenType == JsonTokenType.Number)
        {
            return reader.GetDecimal();
        }

        // SAP sends "" for an amount that has not been set, which is not the
        // same as zero — a zero acquisition cost is a claim about the asset.
        return string.IsNullOrWhiteSpace(raw)
            ? null
            : decimal.Parse(raw, NumberStyles.Number, CultureInfo.InvariantCulture);
    }

    public override void Write(Utf8JsonWriter writer, decimal? value, JsonSerializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(writer);

        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WriteStringValue(value.Value.ToString(CultureInfo.InvariantCulture));
        }
    }
}

/// <summary>The <c>d</c> wrapper every OData v2 response arrives in.</summary>
internal sealed record ODataEnvelope<TPayload>([property: JsonPropertyName("d")] TPayload? D);

/// <summary>The <c>results</c> array inside the wrapper, for a collection.</summary>
internal sealed record ODataCollection<TRow>(
    [property: JsonPropertyName("results")] IReadOnlyList<TRow>? Results,
    [property: JsonPropertyName("__next")] string? Next);

/// <summary>The serializer settings for every SAP call.</summary>
internal static class ODataSerialization
{
    /// <summary>
    /// Built once and shared.
    /// </summary>
    /// <remarks>
    /// Property names are matched case-insensitively because SAP's own casing
    /// varies between the entity set and the expanded navigation properties of
    /// the same service, and a mismatch shows up as a silently null field rather
    /// than an error.
    /// </remarks>
    public static JsonSerializerOptions Options { get; } = Build();

    private static JsonSerializerOptions Build()
    {
        JsonSerializerOptions options = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
        };

        options.Converters.Add(new ODataDateTimeConverter());
        options.Converters.Add(new ODataNullableDateTimeConverter());
        options.Converters.Add(new ODataDecimalConverter());
        options.Converters.Add(new ODataNullableDecimalConverter());

        // Read-only because it is a shared static: a converter added later from
        // one call site would change how every other call site parses. The
        // overload is the one that populates the reflection resolver — the
        // argument-less one throws without it.
        options.MakeReadOnly(populateMissingResolver: true);

        return options;
    }
}
