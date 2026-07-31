using AMS.Api.Common.Auth;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Notifications.Contracts;
using AMS.Api.Modules.Notifications.Domain;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Notifications.Features.EmailSettings;

/// <summary>An SMTP profile as an administrator sees it. Never the password.</summary>
public sealed record EmailProfileRow(
    int Id,
    string ProfileName,
    string Host,
    int Port,
    bool UseSsl,
    string FromAddress,
    string? Username,
    bool HasPassword,
    bool IsDefault,
    bool IsActive);

/// <summary>
/// Creating or changing a profile.
/// </summary>
/// <remarks>
/// <c>Password</c> is null to keep the stored one and empty to clear it — the
/// second case is needed for a relay that authenticates by IP, where a leftover
/// password fails the send.
/// </remarks>
public sealed record SaveEmailProfileRequest(
    string ProfileName,
    string Host,
    int Port,
    bool UseSsl,
    string FromAddress,
    string? Username,
    string? Password,
    bool IsActive);

/// <summary>Where to send the test message.</summary>
public sealed record SendTestEmailRequest(string ToAddress);

/// <summary>
/// Configuring where email goes out from.
/// </summary>
/// <remarks>
/// Without these the outbox drains into nothing: the sender reads the default
/// profile, and a system with no way to create one queues messages that can
/// never be sent. The table existed before the endpoints did, which is exactly
/// the kind of gap that only shows up when somebody tries to use the feature.
/// <para>
/// The password is write-only. It goes in encrypted and is never returned by any
/// response — <see cref="EmailProfileRow.HasPassword"/> says whether one is
/// stored, which is all a form needs to render "leave blank to keep".
/// </para>
/// </remarks>
internal static class EmailSettingEndpoints
{
    /// <summary>Matches the sender's protector purpose, or nothing decrypts.</summary>
    private const string ProtectorPurpose = "AMS.Notifications.SmtpPassword";

    public static RouteGroupBuilder MapEmailSettings(this RouteGroupBuilder group)
    {
        group.MapGet("/email", ListAsync)
             .RequireCapability(Capabilities.SettingsManage)
             .WithName("ListEmailProfiles")
             .WithSummary("SMTP profiles. Passwords are never returned.");

        group.MapPost("/email", CreateAsync)
             .RequireCapability(Capabilities.SettingsManage)
             .WithName("CreateEmailProfile")
             .WithSummary("Add an SMTP profile.");

        group.MapPut("/email/{profileId:int}", UpdateAsync)
             .RequireCapability(Capabilities.SettingsManage)
             .WithName("UpdateEmailProfile")
             .WithSummary("Change a profile. Omit the password to keep the stored one.");

        group.MapPost("/email/{profileId:int}/default", SetDefaultAsync)
             .RequireCapability(Capabilities.SettingsManage)
             .WithName("SetDefaultEmailProfile")
             .WithSummary("Make this the profile everything sends from.");

        group.MapPost("/email/{profileId:int}/test", SendTestAsync)
             .RequireCapability(Capabilities.SettingsManage)
             .WithName("SendTestEmail")
             .WithSummary("Queue a test message through the outbox.");

        return group;
    }

    private static async Task<Ok<IReadOnlyCollection<EmailProfileRow>>> ListAsync(
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        List<EmailProfileRow> rows = await db.Set<EmailSetting>()
            .AsNoTracking()
            .OrderByDescending(setting => setting.IsDefault)
            .ThenBy(setting => setting.ProfileName)
            .Select(setting => new EmailProfileRow(
                setting.Id,
                setting.ProfileName,
                setting.Host,
                setting.Port,
                setting.UseSsl,
                setting.FromAddress,
                setting.Username,
                setting.SmtpPasswordEncrypted != null,
                setting.IsDefault,
                setting.IsActive))
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return TypedResults.Ok<IReadOnlyCollection<EmailProfileRow>>(rows);
    }

    private static async Task<Results<Created<EmailProfileRow>, ProblemHttpResult>> CreateAsync(
        [FromBody] SaveEmailProfileRequest request,
        AmsDbContext db,
        IDataProtectionProvider protection,
        CancellationToken cancellationToken)
    {
        string? invalid = Validate(request);

        if (invalid is not null)
        {
            return TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest);
        }

        if (await db.Set<EmailSetting>()
            .AnyAsync(setting => setting.ProfileName == request.ProfileName, cancellationToken)
            .ConfigureAwait(false))
        {
            return TypedResults.Problem(
                $"A profile called {request.ProfileName} already exists.",
                statusCode: StatusCodes.Status409Conflict);
        }

        EmailSetting profile = new()
        {
            ProfileName = request.ProfileName.Trim(),
            Host = request.Host.Trim(),
            Port = request.Port,
            UseSsl = request.UseSsl,
            FromAddress = request.FromAddress.Trim(),
            Username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username.Trim(),
            SmtpPasswordEncrypted = Protect(protection, request.Password),
            IsActive = request.IsActive,

            // The first profile is the default. Requiring a second call to make
            // the only profile usable is a step everybody forgets, and the
            // symptom is email silently not sending.
            IsDefault = !await db.Set<EmailSetting>().AnyAsync(cancellationToken).ConfigureAwait(false),
        };

        db.Add(profile);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.Created($"/api/settings/email/{profile.Id}", ToRow(profile));
    }

    private static async Task<Results<NoContent, ProblemHttpResult>> UpdateAsync(
        int profileId,
        [FromBody] SaveEmailProfileRequest request,
        AmsDbContext db,
        IDataProtectionProvider protection,
        CancellationToken cancellationToken)
    {
        string? invalid = Validate(request);

        if (invalid is not null)
        {
            return TypedResults.Problem(invalid, statusCode: StatusCodes.Status400BadRequest);
        }

        EmailSetting? profile = await db.Set<EmailSetting>()
            .FirstOrDefaultAsync(setting => setting.Id == profileId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            return TypedResults.Problem("Profile not found.", statusCode: StatusCodes.Status404NotFound);
        }

        profile.ProfileName = request.ProfileName.Trim();
        profile.Host = request.Host.Trim();
        profile.Port = request.Port;
        profile.UseSsl = request.UseSsl;
        profile.FromAddress = request.FromAddress.Trim();
        profile.Username = string.IsNullOrWhiteSpace(request.Username) ? null : request.Username.Trim();
        profile.IsActive = request.IsActive;

        // Null keeps what is stored; empty clears it. A form that always posts
        // the whole object would otherwise blank the password every time
        // somebody corrected the port number.
        if (request.Password is not null)
        {
            profile.SmtpPasswordEncrypted = Protect(protection, request.Password);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Makes one profile the default.
    /// </summary>
    /// <remarks>
    /// Clearing the old default and setting the new one happen in one
    /// transaction because a filtered unique index enforces "exactly one", and
    /// the intermediate state where two rows claim it would be rejected.
    /// </remarks>
    private static async Task<Results<NoContent, ProblemHttpResult>> SetDefaultAsync(
        int profileId,
        AmsDbContext db,
        CancellationToken cancellationToken)
    {
        EmailSetting? profile = await db.Set<EmailSetting>()
            .FirstOrDefaultAsync(setting => setting.Id == profileId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            return TypedResults.Problem("Profile not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!profile.IsActive)
        {
            return TypedResults.Problem(
                "An inactive profile cannot be the default — nothing would send.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await db.ExecuteInTransactionAsync(async token =>
        {
            await db.Set<EmailSetting>()
                .Where(setting => setting.IsDefault && setting.Id != profileId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(setting => setting.IsDefault, false), token)
                .ConfigureAwait(false);

            await db.Set<EmailSetting>()
                .Where(setting => setting.Id == profileId)
                .ExecuteUpdateAsync(setters => setters.SetProperty(setting => setting.IsDefault, true), token)
                .ConfigureAwait(false);

            return true;
        }, cancellationToken).ConfigureAwait(false);

        return TypedResults.NoContent();
    }

    /// <summary>
    /// Queues a test message.
    /// </summary>
    /// <remarks>
    /// Through the outbox rather than sent inline, so the test exercises the
    /// path real mail takes. A test that connected directly would pass while
    /// every actual notification sat unsent.
    /// </remarks>
    private static async Task<Results<Accepted, ProblemHttpResult>> SendTestAsync(
        int profileId,
        [FromBody] SendTestEmailRequest request,
        AmsDbContext db,
        IEmailDispatcher email,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.ToAddress))
        {
            return TypedResults.Problem(
                "Say where the test should go.",
                statusCode: StatusCodes.Status400BadRequest);
        }

        EmailSetting? profile = await db.Set<EmailSetting>()
            .AsNoTracking()
            .FirstOrDefaultAsync(setting => setting.Id == profileId, cancellationToken)
            .ConfigureAwait(false);

        if (profile is null)
        {
            return TypedResults.Problem("Profile not found.", statusCode: StatusCodes.Status404NotFound);
        }

        if (!profile.IsDefault)
        {
            // The sender always uses the default. Testing a non-default profile
            // would report on a configuration that is not the one in use.
            return TypedResults.Problem(
                "Only the default profile can be tested, because it is the one everything sends through.",
                statusCode: StatusCodes.Status409Conflict);
        }

        await email.QueueAsync(
            [
                new EmailMessage(
                    request.ToAddress.Trim(),
                    "AMS test message",
                    $"Sent from the {profile.ProfileName} profile at {clock.UtcNow:yyyy-MM-dd HH:mm} UTC."),
            ],
            cancellationToken).ConfigureAwait(false);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // Accepted, not OK: it is queued. Reporting success before the drain has
        // run would call a broken mail server a working one.
        return TypedResults.Accepted($"/api/settings/email/{profileId}");
    }

    private static byte[]? Protect(IDataProtectionProvider protection, string? password) =>
        string.IsNullOrEmpty(password)
            ? null
            : protection.CreateProtector(ProtectorPurpose)
                        .Protect(System.Text.Encoding.UTF8.GetBytes(password));

    private static string? Validate(SaveEmailProfileRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ProfileName))
        {
            return "The profile needs a name.";
        }

        if (string.IsNullOrWhiteSpace(request.Host))
        {
            return "The profile needs a host.";
        }

        if (string.IsNullOrWhiteSpace(request.FromAddress))
        {
            return "The profile needs a from address.";
        }

        return request.Port is < 1 or > 65535
            ? "That is not a port number."
            : null;
    }

    private static EmailProfileRow ToRow(EmailSetting profile) => new(
        profile.Id,
        profile.ProfileName,
        profile.Host,
        profile.Port,
        profile.UseSsl,
        profile.FromAddress,
        profile.Username,
        profile.SmtpPasswordEncrypted is not null,
        profile.IsDefault,
        profile.IsActive);
}
