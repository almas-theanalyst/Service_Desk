namespace AMS.Api.Modules.Notifications.Domain;

/// <summary>Where an outbound email has got to.</summary>
public enum EmailStatus
{
    Pending = 0,
    Sent = 1,
    Failed = 2,
}

/// <summary>
/// One email waiting to be sent.
/// </summary>
/// <remarks>
/// Queued and drained rather than sent inline, for the same reason the SAP push
/// is: an approval that has already happened must not fail because a mail server
/// is down, and nobody should wait on SMTP to find out whether their allocation
/// went through.
/// <para>
/// The row is the record that the system tried. A send that happens inline and
/// fails leaves nothing behind but a log line, and "did they ever get told?" is
/// the question that actually gets asked.
/// </para>
/// </remarks>
public sealed class EmailOutbox
{
    public long Id { get; set; }

    public string ToAddress { get; set; } = string.Empty;

    public string Subject { get; set; } = string.Empty;

    public string Body { get; set; } = string.Empty;

    /// <summary>True when <see cref="Body"/> is HTML rather than plain text.</summary>
    public bool IsHtml { get; set; }

    public EmailStatus Status { get; set; }

    /// <summary>
    /// How many times sending has been tried.
    /// </summary>
    /// <remarks>
    /// Bounded by the drain. A permanently bad address retried forever fills the
    /// log with one failure and hides every other, and the fix is a person
    /// correcting the address rather than another attempt.
    /// </remarks>
    public int AttemptCount { get; set; }

    /// <summary>The last failure, for whoever has to work out why.</summary>
    public string? LastError { get; set; }

    public DateTime CreatedOnUtc { get; set; }

    public DateTime? SentOnUtc { get; set; }
}
