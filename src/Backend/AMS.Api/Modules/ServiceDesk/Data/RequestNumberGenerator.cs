using System.Globalization;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.ServiceDesk.Data;

/// <summary>
/// Produces the human-facing request numbers: TKT-2026-000123, SRQ-2026-000045.
/// </summary>
/// <remarks>
/// Backed by a database sequence rather than "count the rows and add one".
/// Counting is a read-then-write race: two people raising a ticket in the same
/// second both read the same count and both write the same number, and the
/// unique index then rejects one of them for no reason the user can act on.
/// <para>
/// The sequence is shared across kinds and the prefix distinguishes them, so
/// numbers are unique on their own and a ticket number cannot be confused for a
/// service-request number of the same value.
/// </para>
/// </remarks>
internal sealed class RequestNumberGenerator(AmsDbContext db, IClock clock)
{
    /// <summary>Sequence object created by the migration. Named for the schema it lives in.</summary>
    public const string SequenceName = "ServiceDesk.RequestNumberSequence";

    public async Task<string> NextAsync(RequestKind kind, CancellationToken cancellationToken)
    {
        long next = await NextSequenceValueAsync(cancellationToken).ConfigureAwait(false);

        string prefix = kind switch
        {
            RequestKind.NewService => "SRQ",
            _ => "TKT",
        };

        return string.Create(
            CultureInfo.InvariantCulture,
            $"{prefix}-{clock.Today.Year}-{next:D6}");
    }

    private async Task<long> NextSequenceValueAsync(CancellationToken cancellationToken)
    {
        await using System.Data.Common.DbCommand command = db.Database.GetDbConnection().CreateCommand();

        command.CommandText = $"SELECT NEXT VALUE FOR {SequenceName};";

        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);

        try
        {
            object? value = await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);

            return Convert.ToInt64(value, CultureInfo.InvariantCulture);
        }
        finally
        {
            await db.Database.CloseConnectionAsync().ConfigureAwait(false);
        }
    }
}
