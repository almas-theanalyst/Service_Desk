using System.Data;
using Dapper;

namespace AMS.Api.Modules.Reporting.Data;

/// <summary>
/// Maps a SQL <c>date</c> to <see cref="DateOnly"/>, nullable included.
/// </summary>
/// <remarks>
/// Dapper reads a <c>date</c> column as <see cref="DateTime"/> and cannot bind
/// that to a <c>DateOnly?</c> constructor parameter, so a report with an
/// optional date fails at materialisation — a 500 that appears only when the
/// query is first run against a real column.
/// <para>
/// Registering the handler for <see cref="DateOnly"/> covers
/// <c>Nullable&lt;DateOnly&gt;</c> too, which is the case that was actually
/// broken. The alternative — widening the report records to
/// <see cref="DateTime"/> — would put a meaningless 00:00:00 on an expected
/// return date and invite somebody to compare it against a timestamp.
/// </para>
/// </remarks>
internal sealed class DateOnlyTypeHandler : SqlMapper.TypeHandler<DateOnly>
{
    public override DateOnly Parse(object value) => value switch
    {
        DateOnly date => date,
        DateTime timestamp => DateOnly.FromDateTime(timestamp),
        string text => DateOnly.Parse(text, System.Globalization.CultureInfo.InvariantCulture),
        _ => throw new InvalidCastException($"Cannot read {value?.GetType().Name ?? "null"} as a date."),
    };

    public override void SetValue(IDbDataParameter parameter, DateOnly value)
    {
        ArgumentNullException.ThrowIfNull(parameter);

        parameter.DbType = DbType.Date;
        parameter.Value = value;
    }
}
