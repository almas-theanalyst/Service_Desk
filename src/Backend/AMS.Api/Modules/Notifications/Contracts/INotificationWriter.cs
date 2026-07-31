namespace AMS.Api.Modules.Notifications.Contracts;

/// <summary>One alert to raise for one user.</summary>
/// <param name="UserId">Who to tell.</param>
/// <param name="Text">What happened, in the words the recipient needs.</param>
/// <param name="DeepLink">Client route to the thing it is about, e.g. <c>/assets/42</c>.</param>
public sealed record NotificationEntry(int UserId, string Text, string? DeepLink);

/// <summary>
/// Raises in-app notifications.
/// </summary>
/// <remarks>
/// The Notifications module's write port. Batched and transactional: it adds
/// rows and never saves, so a notification commits with the thing it is about.
/// An allocation approval that succeeded while its notification failed would
/// leave somebody holding an asset nobody told them about; one that failed while
/// its notification succeeded is worse.
/// <para>
/// Callers resolve the recipient. They already hold the ids — the approver, the
/// requester, the employee's linked user — and having this port guess would mean
/// it knowing about every other module's idea of who cares.
/// </para>
/// </remarks>
public interface INotificationWriter
{
    /// <summary>Queues alerts. Silently ignores entries with no recipient.</summary>
    Task WriteAsync(IReadOnlyCollection<NotificationEntry> entries, CancellationToken cancellationToken);
}
