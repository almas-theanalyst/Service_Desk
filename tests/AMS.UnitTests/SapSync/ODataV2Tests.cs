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

    private static SapAssetRecord? Deserialize(string json) =>
        JsonSerializer.Deserialize<SapAssetRecord>(json, Options);
}
