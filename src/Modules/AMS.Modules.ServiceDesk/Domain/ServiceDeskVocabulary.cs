namespace AMS.Modules.ServiceDesk.Domain;

/// <summary>What kind of thing somebody is asking for.</summary>
/// <remarks>
/// Spelled exactly as CK_ServiceRequest_Kind and CK_ServiceTemplate_Kind allow
/// (R2-18). One pipeline carries all three, which is why the kind is a column
/// rather than three tables.
/// </remarks>
public static class RequestKind
{
    /// <summary>A general IT problem with no particular asset.</summary>
    public const string SupportTicket = "SupportTicket";

    /// <summary>A fault on an asset the requester holds.</summary>
    public const string AssetIssue = "AssetIssue";

    /// <summary>A joiner, a machine, an access grant. This one goes through approval.</summary>
    public const string NewService = "NewService";

    /// <summary>The three the database allows.</summary>
    public static readonly string[] All = [SupportTicket, AssetIssue, NewService];
}

/// <summary>How urgent the requester says it is.</summary>
/// <remarks>Spelled exactly as CK_ServiceRequest_Priority allows.</remarks>
public static class RequestPriority
{
    public const string Low = "Low";
    public const string Medium = "Medium";
    public const string High = "High";

    /// <summary>Added by the design: the handbook's priority list omitted it.</summary>
    public const string Critical = "Critical";

    /// <summary>The four the database allows.</summary>
    public static readonly string[] All = [Low, Medium, High, Critical];
}
