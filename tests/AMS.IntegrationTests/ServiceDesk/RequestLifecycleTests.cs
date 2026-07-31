using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.ServiceDesk.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.ServiceDesk;

/// <summary>Driving a ticket through assignment, work and closure.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class RequestLifecycleTests(AmsApiFactory factory)
{
    private sealed record HistoryEntry(DateTime OccurredOnUtc, string EntryText, string PerformedBy);

    private sealed record RequestListItem(int Id, string RequestNumber, string Subject, string Status, bool IsClosed);

    [Fact]
    public async Task FullLifecycle_AssignStartResolveClose_RecordsEveryStep()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Full lifecycle ticket");
        int assigneeId = await AdminUserIdAsync();

        await Post(client, $"/api/requests/{requestId}/assign", new { assignedToUserId = assigneeId });
        await Post(client, $"/api/requests/{requestId}/start", new { notes = (string?)null });
        await Post(client, $"/api/requests/{requestId}/resolve", new { notes = "Replaced the fuser unit" });
        await Post(client, $"/api/requests/{requestId}/close", new { notes = (string?)null });

        await AssertStatusAsync(requestId, RequestStatusMachine.Closed);

        IReadOnlyCollection<HistoryEntry>? history = await (await client.GetAsync(
            Url($"/api/requests/{requestId}/history")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<HistoryEntry>>();

        // Created, assigned, started, resolved, closed. The status says where it
        // is; the history is what answers "who sat on it for three days".
        history.ShouldNotBeNull();
        history.Count.ShouldBe(5);
        history.ShouldContain(entry => entry.EntryText.Contains("Replaced the fuser unit"));
    }

    [Fact]
    public async Task Resolve_WithoutNotes_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Resolve without notes");
        await DriveToInProgressAsync(client, requestId);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/resolve"), new { notes = "   " });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reject_WithoutNotes_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Reject without notes");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/reject"), new { notes = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Resolve_DirectlyFromOpen_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Never picked up");

        // A ticket nobody worked must not be closable as resolved, or the queue
        // can be emptied without anything happening.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/resolve"), new { notes = "Pretending" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Close_BeforeResolving_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Close too early");
        await DriveToInProgressAsync(client, requestId);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/close"), new { notes = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Transition_OnAClosedTicket_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Closed then poked");
        await DriveToClosedAsync(client, requestId);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/start"), new { notes = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Reopen_PutsAClosedTicketBackInTheQueue()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Reopened ticket");
        await DriveToClosedAsync(client, requestId);

        (await client.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/reopen"), new { notes = "Fault came back" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await AssertStatusAsync(requestId, RequestStatusMachine.Open);

        // The resolution and closure timestamps are cleared, so the ageing clock
        // and the open-queue filters treat it as genuinely open again.
        var timestamps = await factory.WithDbAsync(async db =>
            await db.Set<ServiceRequest>()
                .AsNoTracking()
                .Where(request => request.Id == requestId)
                .Select(request => new { request.ResolvedOnUtc, request.ClosedOnUtc })
                .FirstAsync());

        timestamps.ResolvedOnUtc.ShouldBeNull();
        timestamps.ClosedOnUtc.ShouldBeNull();
    }

    [Fact]
    public async Task Hold_ThenResume_ReturnsToInProgress()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Held then resumed");
        await DriveToInProgressAsync(client, requestId);

        await Post(client, $"/api/requests/{requestId}/hold", new { notes = "Waiting on the vendor" });
        await AssertStatusAsync(requestId, RequestStatusMachine.OnHold);

        await Post(client, $"/api/requests/{requestId}/start", new { notes = (string?)null });
        await AssertStatusAsync(requestId, RequestStatusMachine.InProgress);
    }

    [Fact]
    public async Task Assign_NotifiesTheAssignee()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        using HttpClient technician = await TestUsers.CreateAndSignInAsync(
            factory, "desk-assignee", [TestRoles.Technician], allBranches: true);

        int assigneeId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                .Where(user => user.Username == "desk-assignee")
                .Select(user => user.Id)
                .FirstAsync());

        int requestId = await CreateRequestAsync(admin, "Ticket that gets assigned");

        await Post(admin, $"/api/requests/{requestId}/assign", new { assignedToUserId = assigneeId });

        IReadOnlyCollection<NotificationItem>? notifications =
            await (await technician.GetAsync(Url("/api/notifications")))
                .Content.ReadFromJsonAsync<IReadOnlyCollection<NotificationItem>>();

        notifications.ShouldNotBeNull();
        notifications.ShouldContain(item => item.DeepLink == $"/service-desk/{requestId}");
    }

    private sealed record NotificationItem(long Id, string Text, string? DeepLink, bool IsRead);

    [Fact]
    public async Task Transition_ForAnUnknownRequest_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (await client.PostAsJsonAsync(Url("/api/requests/999999/start"), new { notes = (string?)null }))
            .StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Assign_WithoutTheAssignCapability_ReturnsForbidden()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(admin, "Employee cannot assign");

        using HttpClient employee = await TestUsers.CreateAndSignInAsync(
            factory, "desk-plain-employee", [TestRoles.Employee], allBranches: true);

        using HttpResponseMessage response = await employee.PostAsJsonAsync(
            Url($"/api/requests/{requestId}/assign"), new { assignedToUserId = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task ClosedTicket_DropsOutOfTheOpenQueue()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int requestId = await CreateRequestAsync(client, "Should leave the open queue");
        await DriveToClosedAsync(client, requestId);

        IReadOnlyCollection<RequestListItem>? open = await (await client.GetAsync(
            Url("/api/requests?openOnly=true")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<RequestListItem>>();

        open.ShouldNotBeNull();
        open.ShouldNotContain(row => row.Id == requestId);
    }

    // ---------- helpers ----------

    private static async Task Post(HttpClient client, string path, object body)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(Url(path), body);

        response.EnsureSuccessStatusCode();
    }

    private static async Task<int> CreateRequestAsync(HttpClient client, string subject)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            new
            {
                kind = "SupportTicket",
                subject,
                description = (string?)null,
                priority = "Medium",
                assetId = (int?)null,
                onBehalfOfEmployeeId = (int?)null,
            });

        response.EnsureSuccessStatusCode();

        string number = (await response.Content.ReadFromJsonAsync<string>())!;

        IReadOnlyCollection<RequestListItem>? rows = await (await client.GetAsync(Url("/api/requests")))
            .Content.ReadFromJsonAsync<IReadOnlyCollection<RequestListItem>>();

        return rows!.First(row => row.RequestNumber == number).Id;
    }

    private async Task DriveToInProgressAsync(HttpClient client, int requestId)
    {
        await Post(client, $"/api/requests/{requestId}/assign", new { assignedToUserId = await AdminUserIdAsync() });
        await Post(client, $"/api/requests/{requestId}/start", new { notes = (string?)null });
    }

    private async Task DriveToClosedAsync(HttpClient client, int requestId)
    {
        await DriveToInProgressAsync(client, requestId);
        await Post(client, $"/api/requests/{requestId}/resolve", new { notes = "Done" });
        await Post(client, $"/api/requests/{requestId}/close", new { notes = (string?)null });
    }

    private async Task AssertStatusAsync(int requestId, string expected)
    {
        string actual = await factory.WithDbAsync(async db =>
            await db.Set<ServiceRequest>()
                .AsNoTracking()
                .Where(request => request.Id == requestId)
                .Select(request => request.RequestStatus!.StatusName)
                .FirstAsync());

        actual.ShouldBe(expected);
    }

    private async Task<int> AdminUserIdAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Identity.Domain.User>()
                .Where(user => user.Username == "admin")
                .Select(user => user.Id)
                .FirstAsync());

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
