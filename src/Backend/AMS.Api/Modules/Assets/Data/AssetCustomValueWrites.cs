using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>Implements the custom-value write port.</summary>
internal sealed class AssetCustomValueWrites(
    AmsDbContext db,
    IClock clock,
    IUserContext user) : IAssetCustomValueWrites
{
    public async Task<IReadOnlyCollection<CustomValueRejection>> UpsertAsync(
        int assetId,
        IReadOnlyDictionary<string, string?> values,
        bool ignoreUnknownFields,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return [];
        }

        int? categoryId = await db.Set<Asset>()
            .Where(asset => asset.Id == assetId)
            .Select(asset => (int?)asset.AssetCategoryId)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false);

        if (categoryId is null)
        {
            return [new CustomValueRejection("*", "That asset does not exist.")];
        }

        // Definitions for the asset's category only. A field defined for Server
        // is not settable on a Laptop, however similarly it is named.
        List<CustomFieldDefinition> definitions = await db.Set<CustomFieldDefinition>()
            .Include(definition => definition.Options)
            .Where(definition => definition.AssetCategoryId == categoryId.Value && definition.IsActive)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var byName = definitions
            .ToDictionary(definition => definition.FieldName, StringComparer.OrdinalIgnoreCase);

        List<AssetCustomValue> existing = await db.Set<AssetCustomValue>()
            .Where(value => value.AssetId == assetId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        List<CustomValueRejection> rejections = [];

        foreach ((string fieldName, string? raw) in values)
        {
            if (!byName.TryGetValue(fieldName, out CustomFieldDefinition? definition))
            {
                if (!ignoreUnknownFields)
                {
                    rejections.Add(new CustomValueRejection(
                        fieldName,
                        "That field is not defined for this asset's category."));
                }

                continue;
            }

            if (!CustomFieldValueValidator.TryValidate(definition, raw, out CustomValueResult result, out CustomFieldError? error))
            {
                rejections.Add(new CustomValueRejection(error!.FieldName, error.Message));
                continue;
            }

            Apply(assetId, definition, result, existing);
        }

        return rejections;
    }

    /// <summary>
    /// Writes one validated value, updating in place when the field already has
    /// one so the unique index is never the thing that discovers a duplicate.
    /// </summary>
    private void Apply(
        int assetId,
        CustomFieldDefinition definition,
        CustomValueResult result,
        List<AssetCustomValue> existing)
    {
        AssetCustomValue? row = existing.FirstOrDefault(
            candidate => candidate.CustomFieldDefinitionId == definition.Id);

        if (row is null)
        {
            row = new AssetCustomValue
            {
                AssetId = assetId,
                CustomFieldDefinitionId = definition.Id,
            };

            db.Add(row);
            existing.Add(row);
        }

        row.Value = result.Value;
        row.ValueNumber = result.ValueNumber;
        row.ValueDate = result.ValueDate;
        row.OptionId = result.OptionId;
        row.UpdatedOnUtc = clock.UtcNow;
        row.UpdatedBy = user.DisplayName;
    }
}
