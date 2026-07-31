using System.Globalization;
using System.Text.Json;
using AMS.Api.Modules.SapSync.Domain;
using Shouldly;

namespace AMS.UnitTests.SapSync;

/// <summary>
/// The OData v2 wire format.
/// </summary>
/// <remarks>
/// Every one of these is a bug that would otherwise be found in production and
/// nowhere else: a date read as local, an amount parsed under a comma-decimal
/// locale, an empty envelope treated as a failure. None of them throw at the
/// point they go wrong — they produce a plausible number that is not the right
/// one, which is the worst possible failure mode for a finance feed.
/// </remarks>
public sealed class ODataV2Tests
{
    private static readonly JsonSerializerOptions Options = ODataSerialization.Options;

    [Fact]
    public void Date_ReadsEpochMillisecondsAsUtc()
    {
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","CapitalizationDate":"/Date(1698883200000)/"}
            """);

        record.ShouldNotBeNull();
        record.CapitalizationDate.ShouldBe(new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Utc));

        // Unspecified is the kind that passes every test on a UTC build agent
        // and shifts every acquisition date in production.
        record.CapitalizationDate!.Value.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public void Date_WithATrailingOffset_IgnoresTheOffset()
    {
        // The epoch part is already UTC; the offset is a display hint. Applying
        // it as well double-shifts the value.
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","CapitalizationDate":"/Date(1698883200000+0330)/"}
            """);

        record.ShouldNotBeNull();
        record.CapitalizationDate.ShouldBe(new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Date_BeforeTheEpoch_ReadsAsNegativeMilliseconds()
    {
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","CapitalizationDate":"/Date(-2208988800000)/"}
            """);

        record.ShouldNotBeNull();
        record.CapitalizationDate!.Value.Year.ShouldBe(1900);
    }

    [Fact]
    public void Date_ThatIsNull_StaysNull()
    {
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","CapitalizationDate":null}
            """);

        record.ShouldNotBeNull();
        record.CapitalizationDate.ShouldBeNull();
    }

    [Fact]
    public void Date_ThatIsNotTheODataLiteral_Throws()
    {
        // Loudly, because a gateway that has started sending ISO 8601 is a
        // change worth noticing rather than silently reading as null.
        Should.Throw<JsonException>(() => Deserialize("""
            {"AssetNumber":"1000123","CapitalizationDate":"2023-11-02T00:00:00Z"}
            """));
    }

    [Fact]
    public void Decimal_ReadsAQuotedAmount()
    {
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","AcquisitionValue":"124500.75"}
            """);

        record.ShouldNotBeNull();
        record.AcquisitionValue.ShouldBe(124500.75m);
    }

    [Fact]
    public void Decimal_ReadsAnUnquotedAmountToo()
    {
        // Some SAP services quote, some do not, and the same service can differ
        // between an entity set and an expanded navigation property.
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","AcquisitionValue":124500.75}
            """);

        record.ShouldNotBeNull();
        record.AcquisitionValue.ShouldBe(124500.75m);
    }

    [Fact]
    public void Decimal_ParsesUnderACommaDecimalCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;

        try
        {
            // The bug this pins: under de-DE, "1234.56" parsed with the ambient
            // culture reads as 123456, and the register gains two orders of
            // magnitude with nothing thrown and nothing logged.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            SapAssetRecord? record = Deserialize("""
                {"AssetNumber":"1000123","AcquisitionValue":"1234.56"}
                """);

            record.ShouldNotBeNull();
            record.AcquisitionValue.ShouldBe(1234.56m);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Decimal_ThatIsAnEmptyString_ReadsAsNullNotZero()
    {
        // SAP sends "" for an amount that was never set. Zero is a claim about
        // the asset; absent is not.
        SapAssetRecord? record = Deserialize("""
            {"AssetNumber":"1000123","AcquisitionValue":""}
            """);

        record.ShouldNotBeNull();
        record.AcquisitionValue.ShouldBeNull();
    }

    [Fact]
    public void Envelope_UnwrapsResults()
    {
        ODataEnvelope<ODataCollection<SapAssetRecord>>? envelope =
            JsonSerializer.Deserialize<ODataEnvelope<ODataCollection<SapAssetRecord>>>(
                """
                {"d":{"results":[{"AssetNumber":"1000123"},{"AssetNumber":"1000124"}]}}
                """,
                Options);

        envelope.ShouldNotBeNull();
        envelope.D.ShouldNotBeNull();
        envelope.D.Results.ShouldNotBeNull();
        envelope.D.Results.Count.ShouldBe(2);
    }

    [Fact]
    public void Envelope_WithNoResults_IsEmptyRatherThanNull()
    {
        ODataEnvelope<ODataCollection<SapAssetRecord>>? envelope =
            JsonSerializer.Deserialize<ODataEnvelope<ODataCollection<SapAssetRecord>>>(
                """{"d":{"results":[]}}""",
                Options);

        envelope.ShouldNotBeNull();
        envelope.D!.Results.ShouldBeEmpty();
    }

    [Fact]
    public void PropertyNames_AreMatchedCaseInsensitively()
    {
        // SAP's casing varies between an entity set and its expanded navigation
        // properties, and a mismatch reads as a silently null field.
        SapAssetRecord? record = Deserialize("""
            {"assetNumber":"1000123","acquisitionValue":"99.50"}
            """);

        record.ShouldNotBeNull();
        record.AssetNumber.ShouldBe("1000123");
        record.AcquisitionValue.ShouldBe(99.50m);
    }

    [Fact]
    public void Posting_WritesDatesAndAmountsInSapsOwnFormat()
    {
        string json = JsonSerializer.Serialize(
            new SapTransferPosting(
                "1000123",
                "Branch",
                "CC-100",
                "CC-200",
                "1000",
                "2000",
                new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Utc),
                "AMS-TR-7"),
            Options);

        // Round-tripping matters more than the exact text: what goes out has to
        // be readable by the same converters that read what comes back.
        json.ShouldContain("/Date(1698883200000)/");
    }

    // ----------------------------------------------------------------- direct
    //
    // The converters below are exercised against the types themselves rather
    // than through a SAP contract, because none of the contracts currently
    // declares a non-nullable date or any decimal at all. They are registered on
    // a shared, read-only JsonSerializerOptions, so the first contract that does
    // declare one picks up this behaviour with nothing else changed — which
    // makes it worth having pinned before that happens rather than after.

    [Fact]
    public void Date_NonNullable_ReadsTheSameLiteral()
    {
        DateTime read = JsonSerializer.Deserialize<DateTime>("\"/Date(1698883200000)/\"", Options);

        // A contract with a mandatory date takes a different code path from one
        // with an optional date, and "mandatory" is the one a finance feed is
        // more likely to declare.
        read.ShouldBe(new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Utc));
        read.Kind.ShouldBe(DateTimeKind.Utc);
    }

    [Fact]
    public void Date_NonNullable_ThatIsNotTheLiteral_Throws() =>
        Should.Throw<JsonException>(
            () => JsonSerializer.Deserialize<DateTime>("\"2023-11-02T00:00:00Z\"", Options));

    [Fact]
    public void Date_RoundTrips()
    {
        DateTime original = new(2026, 7, 30, 9, 15, 30, DateTimeKind.Utc);

        DateTime read = JsonSerializer.Deserialize<DateTime>(
            JsonSerializer.Serialize(original, Options),
            Options);

        // The property that actually matters: what this app posts to SAP has to
        // be readable by the same converters that read what SAP sends back.
        read.ShouldBe(original);
    }

    [Fact]
    public void Date_WrittenFromAnUnspecifiedKind_IsTreatedAsUtc()
    {
        // An Unspecified timestamp is the bug that survives every test run on a
        // machine set to UTC and then shifts every posting by five and a half
        // hours in production. Pinned to the same instant as its UTC twin.
        string unspecified = JsonSerializer.Serialize(
            new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Unspecified),
            Options);

        string utc = JsonSerializer.Serialize(
            new DateTime(2023, 11, 2, 0, 0, 0, DateTimeKind.Utc),
            Options);

        unspecified.ShouldBe(utc);
    }

    [Fact]
    public void Date_Nullable_RoundTripsBothWays()
    {
        JsonSerializer.Serialize<DateTime?>(null, Options).ShouldBe("null");

        DateTime? read = JsonSerializer.Deserialize<DateTime?>(
            JsonSerializer.Serialize<DateTime?>(
                new DateTime(2026, 7, 30, 9, 0, 0, DateTimeKind.Utc),
                Options),
            Options);

        read.ShouldBe(new DateTime(2026, 7, 30, 9, 0, 0, DateTimeKind.Utc));
    }

    [Fact]
    public void Decimal_NonNullable_ReadsAQuotedAmount() =>
        JsonSerializer.Deserialize<decimal>("\"84250.75\"", Options).ShouldBe(84250.75m);

    [Fact]
    public void Decimal_NonNullable_ReadsAnUnquotedAmount() =>
        JsonSerializer.Deserialize<decimal>("84250.75", Options).ShouldBe(84250.75m);

    [Fact]
    public void Decimal_NonNullable_ThatIsNeither_Throws() =>
        Should.Throw<JsonException>(() => JsonSerializer.Deserialize<decimal>("true", Options));

    [Fact]
    public void Decimal_IsWrittenQuoted_BecauseSapQuotesItsOwn()
    {
        // A currency amount that round-trips through a JSON number is a currency
        // amount that has been through a binary float.
        JsonSerializer.Serialize(84250.75m, Options).ShouldBe("\"84250.75\"");
    }

    [Fact]
    public void Decimal_RoundTripsWithoutLosingScale()
    {
        const decimal original = 1234567.89m;

        decimal read = JsonSerializer.Deserialize<decimal>(
            JsonSerializer.Serialize(original, Options),
            Options);

        read.ShouldBe(original);
    }

    [Fact]
    public void Decimal_KeepsTrailingZeroesThatCarryScale()
    {
        // 10.50 and 10.5 are the same number and a different statement about
        // precision. SAP sends the scale it holds; posting a narrower one back
        // invites the gateway to reject the document.
        JsonSerializer.Serialize(10.50m, Options).ShouldBe("\"10.50\"");
    }

    [Fact]
    public void Decimal_Nullable_ReadsAnUnquotedAmount() =>
        JsonSerializer.Deserialize<decimal?>("84250.75", Options).ShouldBe(84250.75m);

    [Fact]
    public void Decimal_Nullable_ReadsNullAsNull() =>
        JsonSerializer.Deserialize<decimal?>("null", Options).ShouldBeNull();

    [Fact]
    public void Decimal_Nullable_RoundTripsBothWays()
    {
        JsonSerializer.Serialize<decimal?>(null, Options).ShouldBe("null");

        decimal? read = JsonSerializer.Deserialize<decimal?>(
            JsonSerializer.Serialize<decimal?>(84250.75m, Options),
            Options);

        read.ShouldBe(84250.75m);
    }

    [Fact]
    public void Decimal_Nullable_IsWrittenUnderTheInvariantCulture()
    {
        CultureInfo original = CultureInfo.CurrentCulture;

        try
        {
            // On a comma-decimal host, "84250,75" is what SAP would be sent —
            // and the gateway reads it as a thousands separator, so the asset
            // register gains two orders of magnitude with nothing thrown.
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");

            JsonSerializer.Serialize<decimal?>(84250.75m, Options).ShouldBe("\"84250.75\"");
            JsonSerializer.Serialize(84250.75m, Options).ShouldBe("\"84250.75\"");
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void Options_AreReadOnlySoNoCallSiteCanChangeHowAnotherParses()
    {
        // A shared static. A converter added later from one call site would
        // change how every other call site reads the same wire format.
        Options.IsReadOnly.ShouldBeTrue();

        Should.Throw<InvalidOperationException>(
            () => Options.Converters.Add(new ODataDecimalConverter()));
    }

    private static SapAssetRecord? Deserialize(string json) =>
        JsonSerializer.Deserialize<SapAssetRecord>(json, Options);
}
