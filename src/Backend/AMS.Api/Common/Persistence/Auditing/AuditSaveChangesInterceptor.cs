using System.Globalization;
using AMS.Api.Common.Persistence.Abstractions;
using AMS.Api.Common.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AMS.Api.Common.Persistence.Auditing;

/// <summary>
/// Fills audit stamps and writes the field-level trail on every save.
/// </summary>
/// <remarks>
/// Doing this in an interceptor rather than in each handler is the point: an
/// audit trail that depends on every feature remembering to write it is an
/// audit trail with holes in exactly the places that later matter.
/// </remarks>
internal sealed class AuditSaveChangesInterceptor(IClock clock, IAuditIdentity identity)
    : SaveChangesInterceptor
{
    /// <summary>
    /// Columns never copied into the trail. Their old and new values are
    /// secrets, and a change log that records them is a second, unguarded copy.
    /// </summary>
    private static readonly HashSet<string> ExcludedFields = new(StringComparer.Ordinal)
    {
        "PasswordHash",
        // The TOTP shared secret. Without this entry, any edit to a user row —
        // a rename, a lockout, a branch change — copies the encrypted secret
        // into the audit table as old and new values, which is a second copy of
        // the second factor sitting in a table nobody guards as carefully.
        "MfaSecretEncrypted",
        "CodeHash",
        "LicenseKeyEncrypted",
        "SmtpPasswordEncrypted",
        "OsKeyEncrypted",
        "ApiKeyHash",
        "RowVersion",
    };

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is not null)
        {
            Apply(eventData.Context);
        }

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is not null)
        {
            Apply(eventData.Context);
        }

        return base.SavingChanges(eventData, result);
    }

    private void Apply(DbContext context)
    {
        DateTime now = clock.UtcNow;
        string who = identity.Name;
        List<AssetFieldAudit> audits = [];

        foreach (EntityEntry entry in context.ChangeTracker.Entries())
        {
            if (entry.Entity is IAuditable auditable)
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        auditable.CreatedOnUtc = now;
                        auditable.CreatedBy = who;
                        break;
                    case EntityState.Modified:
                        auditable.ModifiedOnUtc = now;
                        auditable.ModifiedBy = who;
                        break;
                    default:
                        break;
                }
            }

            if (entry.State == EntityState.Modified && entry.Entity is not AssetFieldAudit)
            {
                audits.AddRange(CollectChanges(entry, now, who));
            }
        }

        if (audits.Count > 0)
        {
            context.Set<AssetFieldAudit>().AddRange(audits);
        }
    }

    private static IEnumerable<AssetFieldAudit> CollectChanges(EntityEntry entry, DateTime now, string who)
    {
        string entityName = entry.Metadata.ClrType.Name;
        string entityId = entry.Properties
            .FirstOrDefault(property => property.Metadata.IsPrimaryKey())
            ?.CurrentValue?.ToString() ?? string.Empty;

        int? assetId = entry.Properties
            .FirstOrDefault(property => string.Equals(property.Metadata.Name, "AssetId", StringComparison.Ordinal))
            ?.CurrentValue as int?;

        if (assetId is null && string.Equals(entityName, "Asset", StringComparison.Ordinal))
        {
            assetId = int.TryParse(entityId, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
                ? parsed
                : null;
        }

        foreach (PropertyEntry property in entry.Properties)
        {
            if (!property.IsModified || ExcludedFields.Contains(property.Metadata.Name))
            {
                continue;
            }

            string? before = Format(property.OriginalValue);
            string? after = Format(property.CurrentValue);

            if (string.Equals(before, after, StringComparison.Ordinal))
            {
                continue;
            }

            yield return new AssetFieldAudit
            {
                EntityName = entityName,
                EntityId = entityId,
                AssetId = assetId,
                FieldName = property.Metadata.Name,
                OldValue = before,
                NewValue = after,
                ChangedOnUtc = now,
                ChangedBy = who,
            };
        }
    }

    private static string? Format(object? value) => value switch
    {
        null => null,
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };
}
