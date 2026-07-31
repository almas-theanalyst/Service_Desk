using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Assets.Contracts;
using AMS.Api.Modules.Assets.Domain;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Features.ManageCustomFields;

/// <summary>A field definition and its choices, as the form builder needs them.</summary>
public sealed record CustomFieldDetail(
    int Id,
    int AssetCategoryId,
    string FieldName,
    string DisplayLabel,
    string FieldType,
    bool IsRequired,
    decimal? MinValue,
    decimal? MaxValue,
    string? ValidationRegex,
    int DisplayOrder,
    bool IsActive,
    IReadOnlyCollection<string> Options);

/// <summary>A new or edited field definition.</summary>
public sealed record SaveCustomFieldRequest(
    int AssetCategoryId,
    string FieldName,
    string DisplayLabel,
    CustomFieldType FieldType,
    bool IsRequired,
    decimal? MinValue,
    decimal? MaxValue,
    string? ValidationRegex,
    int DisplayOrder);

/// <summary>One choice to add to a dropdown.</summary>
public sealed record AddOptionRequest(string OptionValue, int DisplayOrder);

/// <summary>Values to store against an asset, by field name.</summary>
public sealed record SetCustomValuesRequest(IReadOnlyDictionary<string, string?> Values);

/// <summary>Defining custom fields, and setting their values on an asset.</summary>
internal static class CustomFieldEndpoints
{
    private const int UniqueIndexViolation = 2601;
    private const int UniqueConstraintViolation = 2627;

    public static RouteGroupBuilder MapCustomFields(this RouteGroupBuilder group)
    {
        group.MapGet("/custom-fields", ListAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("ListCustomFields")
             .WithSummary("Field definitions for a category, in display order.");

        group.MapPost("/custom-fields", CreateAsync)
             .RequireCapability(Capabilities.CustomFieldManage)
             .WithName("CreateCustomField")
             .WithSummary("Define a custom field for a category.");

        group.MapPost("/custom-fields/{definitionId:int}/options", AddOptionAsync)
             .RequireCapability(Capabilities.CustomFieldManage)
             .WithName("AddCustomFieldOption")
             .WithSummary("Add a choice to a dropdown field.");

        group.MapPost("/custom-fields/{definitionId:int}/retire", RetireAsync)
             .RequireCapability(Capabilities.CustomFieldManage)
             .WithName("RetireCustomField")
             .WithSummary("Retire a field. Existing values stay readable.");

        group.MapGet("/{assetId:int}/custom-values", GetValuesAsync)
             .RequireCapability(Capabilities.AssetView)
             .WithName("GetAssetCustomValues")
             .WithSummary("Custom values recorded against one asset.");

        group.MapPut("/{assetId:int}/custom-values", SetValuesAsync)
             .RequireCapability(Capabilities.AssetEdit)
             .WithName("SetAssetCustomValues")
             .WithSummary("Store custom values against one asset.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<CustomFieldDetail>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken,
        [FromQuery] int? categoryId = null,
        [FromQuery] bool includeRetired = false)
    {
        IQueryable<CustomFieldDefinition> query = db.Set<CustomFieldDefinition>()
            .AsNoTracking()
            .Include(definition => definition.Options);

        if (categoryId is { } id)
        {
            query = query.Where(definition => definition.AssetCategoryId == id);
        }

        if (!includeRetired)
        {
            query = query.Where(definition => definition.IsActive);
        }

        List<CustomFieldDefinition> definitions = await query
            .OrderBy(definition => definition.DisplayOrder)
            .ThenBy(definition => definition.DisplayLabel)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        CustomFieldDetail[] rows =
        [
            .. definitions.Select(definition => new CustomFieldDetail(
                definition.Id,
                definition.AssetCategoryId,
                definition.FieldName,
                definition.DisplayLabel,
                definition.FieldType.ToString(),
                definition.IsRequired,
                definition.MinValue,
                definition.MaxValue,
                definition.ValidationRegex,
                definition.DisplayOrder,
                definition.IsActive,
                [.. definition.Options
                    .Where(option => option.IsActive)
                    .OrderBy(option => option.DisplayOrder)
                    .Select(option => option.OptionValue)]))
        ];

        return TypedResults.Ok<IReadOnlyCollection<CustomFieldDetail>>(rows);
    }

    private static async Task<Results<Created<CustomFieldDetail>, ProblemHttpResult>> CreateAsync(
        [FromBody] SaveCustomFieldRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.FieldName) || string.IsNullOrWhiteSpace(request.DisplayLabel))
        {
            return TypedResults.Problem(
                "A field needs both a name and a label.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (request.MinValue is { } min && request.MaxValue is { } max && max < min)
        {
            return TypedResults.Problem(
                "The maximum cannot be below the minimum.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        bool categoryExists = await db.Set<AssetCategory>()
            .AnyAsync(category => category.Id == request.AssetCategoryId, cancellationToken)
            .ConfigureAwait(false);

        if (!categoryExists)
        {
            return TypedResults.Problem("That category does not exist.", statusCode: StatusCodes.Status404NotFound);
        }

        CustomFieldDefinition definition = new()
        {
            AssetCategoryId = request.AssetCategoryId,
            FieldName = request.FieldName.Trim(),
            DisplayLabel = request.DisplayLabel.Trim(),
            FieldType = request.FieldType,
            IsRequired = request.IsRequired,
            MinValue = request.MinValue,
            MaxValue = request.MaxValue,
            ValidationRegex = request.ValidationRegex,
            DisplayOrder = request.DisplayOrder,
        };

        db.Add(definition);

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"'{request.FieldName}' is already defined for that category.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.Created(
            $"/api/assets/custom-fields/{definition.Id}",
            new CustomFieldDetail(
                definition.Id,
                definition.AssetCategoryId,
                definition.FieldName,
                definition.DisplayLabel,
                definition.FieldType.ToString(),
                definition.IsRequired,
                definition.MinValue,
                definition.MaxValue,
                definition.ValidationRegex,
                definition.DisplayOrder,
                definition.IsActive,
                []));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> AddOptionAsync(
        int definitionId,
        [FromBody] AddOptionRequest request,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        CustomFieldDefinition? definition = await db.Set<CustomFieldDefinition>()
            .FirstOrDefaultAsync(candidate => candidate.Id == definitionId, cancellationToken)
            .ConfigureAwait(false);

        if (definition is null)
        {
            return TypedResults.Problem("Field not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (definition.FieldType != CustomFieldType.Dropdown)
        {
            return TypedResults.Problem(
                "Only a dropdown field has options.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        if (string.IsNullOrWhiteSpace(request.OptionValue))
        {
            return TypedResults.Problem("An option needs a value.", statusCode: StatusCodes.Status400BadRequest);
        }

        db.Add(new CustomFieldOption
        {
            CustomFieldDefinitionId = definitionId,
            OptionValue = request.OptionValue.Trim(),
            DisplayOrder = request.DisplayOrder,
        });

        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException exception)
            when (exception.InnerException is SqlException { Number: UniqueIndexViolation or UniqueConstraintViolation })
        {
            return TypedResults.Problem(
                $"'{request.OptionValue}' is already an option on that field.",
                statusCode: StatusCodes.Status409Conflict);
        }

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Retires a field. Never deletes one.
    /// </summary>
    /// <remarks>
    /// Deleting a definition with values against it either orphans them or
    /// cascades them away, and both lose information somebody entered.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> RetireAsync(
        int definitionId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        CustomFieldDefinition? definition = await db.Set<CustomFieldDefinition>()
            .FirstOrDefaultAsync(candidate => candidate.Id == definitionId, cancellationToken)
            .ConfigureAwait(false);

        if (definition is null)
        {
            return TypedResults.Problem("Field not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!definition.IsActive)
        {
            return TypedResults.Problem(
                "That field is already retired.",
                statusCode: StatusCodes.Status409Conflict);
        }

        definition.IsActive = false;

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    private static async Task<Results<Ok<IReadOnlyDictionary<string, string?>>, ProblemHttpResult>> GetValuesAsync(
        int assetId,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([assetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(assetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        var valueRows = await db.Set<AssetCustomValue>()
            .AsNoTracking()
            .Where(value => value.AssetId == assetId)
            // Projected in SQL first, then keyed in memory. ToDictionaryAsync
            // applies its selectors client-side, so a navigation used as the key
            // is dereferenced after materialisation — and without an Include it
            // is null. The "!" made that a runtime NullReferenceException rather
            // than a compile error.
            .Select(value => new { FieldName = value.Definition!.FieldName, value.Value })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        var values = valueRows
            .ToDictionary(row => row.FieldName, row => row.Value, StringComparer.Ordinal);

        return TypedResults.Ok<IReadOnlyDictionary<string, string?>>(values);
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> SetValuesAsync(
        int assetId,
        [FromBody] SetCustomValuesRequest request,
        AmsDbContext db,
        IUserContext caller,
        IAssetDescriptorReads assets,
        IAssetCustomValueWrites customValues,
        CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, AssetDescriptor> descriptors = await assets
            .DescribeAsync([assetId], cancellationToken)
            .ConfigureAwait(false);

        if (!descriptors.TryGetValue(assetId, out AssetDescriptor? asset)
            || !caller.CanReachBranch(asset.CurrentLocationId))
        {
            return TypedResults.Problem("Asset not found.", statusCode: StatusCodes.Status404NotFound);
        }

        IReadOnlyCollection<CustomValueRejection> rejections = await customValues
            .UpsertAsync(assetId, request.Values, ignoreUnknownFields: false, cancellationToken)
            .ConfigureAwait(false);

        if (rejections.Count > 0)
        {
            // Every rejection, not just the first. A form that reports one error
            // per submission makes filling in five fields a five-round trip.
            return TypedResults.Problem(
                string.Join(" ", rejections.Select(rejection => rejection.Message)),
                statusCode: StatusCodes.Status400BadRequest);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }
}
