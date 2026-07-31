namespace AMS.Api.Modules.Assets.Contracts;

/// <summary>One field that could not be stored, and why.</summary>
public sealed record CustomValueRejection(string FieldName, string Message);

/// <summary>
/// Writes custom field values for an asset, validating each against its
/// definition.
/// </summary>
/// <remarks>
/// Published so the discovery agent can record <c>battery_health</c> without
/// naming <c>Assets.Domain</c>. Batched, and it enlists in the caller's
/// transaction rather than saving — an agent inventory post writes the
/// specification, the custom values and a timeline entry, and those commit
/// together or not at all.
/// <para>
/// Unknown field names are ignored rather than rejected when the caller is an
/// agent: a fleet mid-rollout reports fields the category has not defined yet,
/// and failing the whole inventory post over one of them would lose the rest.
/// The interactive path rejects them, because a person typing into a form should
/// be told.
/// </para>
/// </remarks>
public interface IAssetCustomValueWrites
{
    /// <summary>
    /// Validates and stores values by field name.
    /// </summary>
    /// <param name="assetId">The asset.</param>
    /// <param name="values">Field name to raw value. A null value clears the field.</param>
    /// <param name="ignoreUnknownFields">
    /// True for machine callers, which may report fields the category has not
    /// defined. False for interactive callers, where an unknown field is a
    /// mistake worth surfacing.
    /// </param>
    /// <param name="cancellationToken">Cancellation.</param>
    /// <returns>Rejections, empty when everything was stored.</returns>
    Task<IReadOnlyCollection<CustomValueRejection>> UpsertAsync(
        int assetId,
        IReadOnlyDictionary<string, string?> values,
        bool ignoreUnknownFields,
        CancellationToken cancellationToken);
}
