using System.Data;
using System.Security.Claims;
using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence.Auditing;
using AMS.Api.Modules.Reporting.Data;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace AMS.UnitTests.Persistence;

/// <summary>
/// Who a change is stamped as, and how a date reaches a report.
/// </summary>
/// <remarks>
/// The audit stamps are the thing people trust when the register and reality
/// disagree, and neither of these fails loudly. A user id that will not parse
/// becomes a null and the row is stamped against nobody; a background job that
/// picked up whoever last signed in stamps a night's work against a person who
/// was asleep. Both look entirely ordinary in the table.
/// </remarks>
public sealed class AuditIdentityTests
{
    [Fact]
    public void HttpIdentity_ReadsTheSignedInUser()
    {
        HttpAuditIdentity identity = HttpIdentity(name: "vikram.s", userId: "42");

        identity.Name.ShouldBe("vikram.s");
        identity.UserId.ShouldBe(42);
    }

    [Fact]
    public void HttpIdentity_WithNoRequest_StampsAsSystem()
    {
        // Startup seeding and anything running outside a request. "system" is a
        // truthful answer; the signed-in user's name would not be.
        HttpAuditIdentity identity = new(new HttpContextAccessor());

        identity.Name.ShouldBe("system");
        identity.UserId.ShouldBeNull();
    }

    [Fact]
    public void HttpIdentity_WithNoUserIdClaim_StillNamesTheUser()
    {
        HttpAuditIdentity identity = HttpIdentity(name: "vikram.s", userId: null);

        // The name is what a person reads in the audit column. Losing it because
        // one claim is absent would make the row unattributable to anybody.
        identity.Name.ShouldBe("vikram.s");
        identity.UserId.ShouldBeNull();
    }

    [Fact]
    public void HttpIdentity_WithAnUnparseableUserIdClaim_ReadsAsNull()
    {
        HttpAuditIdentity identity = HttpIdentity(name: "vikram.s", userId: "not-a-number");

        // Null rather than throwing. A malformed claim must not turn every write
        // in the request into a 500 — the stamp degrades, the work continues.
        identity.UserId.ShouldBeNull();
    }

    [Fact]
    public void HttpIdentity_ParsesTheUserIdUnderTheInvariantCulture()
    {
        // Digits, so no separator is involved either way — but pinned because
        // the parse is culture-sensitive by default and the fix is invisible.
        HttpAuditIdentity identity = HttpIdentity(name: "vikram.s", userId: "1234567");

        identity.UserId.ShouldBe(1234567);
    }

    [Fact]
    public void BackgroundIdentity_StampsTheJobRatherThanAPerson()
    {
        BackgroundAuditIdentity identity = new("sap-pull");

        // The worker has no request and no principal. Stamping a night's SAP
        // pull against whoever last signed in attributes thousands of rows to
        // somebody who was asleep.
        identity.Name.ShouldBe("sap-pull");
        identity.UserId.ShouldBeNull();
    }

    private static HttpAuditIdentity HttpIdentity(string name, string? userId)
    {
        List<Claim> claims = [new Claim(ClaimTypes.Name, name)];

        if (userId is not null)
        {
            claims.Add(new Claim(AmsClaimTypes.UserId, userId));
        }

        DefaultHttpContext context = new()
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")),
        };

        return new HttpAuditIdentity(new HttpContextAccessor { HttpContext = context });
    }
}

/// <summary>
/// Reading a SQL <c>date</c> into a <see cref="DateOnly"/>.
/// </summary>
/// <remarks>
/// Dapper reads a <c>date</c> column as <see cref="DateTime"/> and cannot bind
/// that to a <c>DateOnly?</c> constructor parameter, so a report with an optional
/// date fails at materialisation — a 500 that appears only the first time the
/// query meets a real column.
/// </remarks>
public sealed class DateOnlyTypeHandlerTests
{
    private static readonly DateOnlyTypeHandler Handler = new();

    [Fact]
    public void Parse_FromADateTime_DropsTheTimeRatherThanFailing()
    {
        // The case that was actually broken. SQL Server hands back a DateTime
        // for a date column whatever the CLR property says.
        Handler.Parse(new DateTime(2026, 7, 30, 13, 45, 12, DateTimeKind.Unspecified))
               .ShouldBe(new DateOnly(2026, 7, 30));
    }

    [Fact]
    public void Parse_FromADateOnly_PassesItThrough() =>
        Handler.Parse(new DateOnly(2026, 7, 30)).ShouldBe(new DateOnly(2026, 7, 30));

    [Fact]
    public void Parse_FromAnIsoString_ReadsItUnderTheInvariantCulture()
    {
        // On a host set to a day-first or month-first locale, "2026-07-30" and
        // "07/30/2026" disagree about which number is the month — and both parse.
        Handler.Parse("2026-07-30").ShouldBe(new DateOnly(2026, 7, 30));
    }

    [Fact]
    public void Parse_FromSomethingElse_SaysWhatItWasHanded()
    {
        InvalidCastException thrown =
            Should.Throw<InvalidCastException>(() => Handler.Parse(42));

        // The message names the type, because this surfaces as a report that
        // will not materialise and the column is not obvious from the stack.
        thrown.Message.ShouldContain("Int32");
    }

    [Fact]
    public void SetValue_BindsAsADateRatherThanATimestamp()
    {
        FakeParameter parameter = new();

        Handler.SetValue(parameter, new DateOnly(2026, 7, 30));

        // DbType.Date, not DateTime: a parameter typed as a timestamp makes the
        // server compare a date column against 00:00:00 and quietly miss rows
        // on the boundary.
        parameter.DbType.ShouldBe(DbType.Date);
        parameter.Value.ShouldBe(new DateOnly(2026, 7, 30));
    }

    [Fact]
    public void SetValue_WithNoParameter_Throws() =>
        Should.Throw<ArgumentNullException>(
            () => Handler.SetValue(null!, new DateOnly(2026, 7, 30)));

    private sealed class FakeParameter : IDbDataParameter
    {
        public byte Precision { get; set; }

        public byte Scale { get; set; }

        public int Size { get; set; }

        public DbType DbType { get; set; }

        public ParameterDirection Direction { get; set; }

        public bool IsNullable => true;

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string ParameterName { get; set; } = string.Empty;

        [System.Diagnostics.CodeAnalysis.AllowNull]
        public string SourceColumn { get; set; } = string.Empty;

        public DataRowVersion SourceVersion { get; set; }

        public object? Value { get; set; }
    }
}
