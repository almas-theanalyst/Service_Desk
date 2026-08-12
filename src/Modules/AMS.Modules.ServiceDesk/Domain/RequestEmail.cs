namespace AMS.Modules.ServiceDesk.Domain;

/// <summary>
/// Mirrors <c>[ServiceDesk].[RequestEmail]</c> in AMS_Consolidated_Design_v2.sql.
/// </summary>
public sealed class RequestEmail
{
    public int Id { get; set; }

    public int ServiceRequestId { get; set; }

    public required string Direction { get; set; }

    public required string ToAddresses { get; set; }

    public string? CcAddresses { get; set; }

    public required string Subject { get; set; }

    public required string Body { get; set; }

    public bool IsHtml { get; set; }

    public required string Status { get; set; }

    public string? LastError { get; set; }

    public long? EmailOutboxId { get; set; }

    public int? SentByUserId { get; set; }

    public DateTime QueuedOnUtc { get; set; }

    public DateTime? SentOnUtc { get; set; }
}
