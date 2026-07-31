using AMS.Api.Common.Persistence;
using AMS.Api.Modules.Notifications.Domain;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using MimeKit;
using MimeKit.Text;

namespace AMS.Api.Modules.Notifications.Data;

/// <summary>
/// Sends over SMTP using the configured profile.
/// </summary>
/// <remarks>
/// MailKit rather than <c>System.Net.Mail.SmtpClient</c>, which Microsoft
/// documents as obsolete for new development and which cannot negotiate STARTTLS
/// correctly against several common servers.
/// <para>
/// The profile is read per send rather than cached. Changing the mail host is a
/// thing somebody does while the system is up, and a cached profile means the
/// change appears not to work until the next restart.
/// </para>
/// </remarks>
internal sealed class SmtpEmailSender(AmsDbContext db, IDataProtectionProvider protectionProvider) : IEmailSender
{
    /// <summary>
    /// Its own protector purpose.
    /// </summary>
    /// <remarks>
    /// A separate purpose from the MFA secret's, so a bug that hands the wrong
    /// ciphertext to the wrong reader fails to decrypt rather than succeeding.
    /// </remarks>
    private const string ProtectorPurpose = "AMS.Notifications.SmtpPassword";

    private readonly IDataProtector protector = protectionProvider.CreateProtector(ProtectorPurpose);

    public async Task SendAsync(
        string toAddress,
        string subject,
        string body,
        bool isHtml,
        CancellationToken cancellationToken)
    {
        EmailSetting profile = await db.Set<EmailSetting>()
            .AsNoTracking()
            .Where(setting => setting.IsActive && setting.IsDefault)
            .FirstOrDefaultAsync(cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(
                "No active default email profile is configured, so nothing can be sent.");

        MimeMessage message = new();
        message.From.Add(MailboxAddress.Parse(profile.FromAddress));
        message.To.Add(MailboxAddress.Parse(toAddress));
        message.Subject = subject;
        message.Body = new TextPart(isHtml ? TextFormat.Html : TextFormat.Plain) { Text = body };

        using SmtpClient client = new();

        // StartTlsWhenAvailable rather than SslOnConnect: port 587 with STARTTLS
        // is what most corporate relays run, and demanding implicit TLS fails
        // against them with an error that reads like a certificate problem.
        await client.ConnectAsync(
            profile.Host,
            profile.Port,
            profile.UseSsl ? SecureSocketOptions.StartTlsWhenAvailable : SecureSocketOptions.None,
            cancellationToken).ConfigureAwait(false);

        if (!string.IsNullOrWhiteSpace(profile.Username) && profile.SmtpPasswordEncrypted is not null)
        {
            await client.AuthenticateAsync(
                profile.Username,
                System.Text.Encoding.UTF8.GetString(protector.Unprotect(profile.SmtpPasswordEncrypted)),
                cancellationToken).ConfigureAwait(false);
        }

        await client.SendAsync(message, cancellationToken).ConfigureAwait(false);
        await client.DisconnectAsync(quit: true, cancellationToken).ConfigureAwait(false);
    }
}
