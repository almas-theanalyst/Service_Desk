using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.ServiceDesk.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.ServiceDesk;

/// <summary>Raising tickets, numbering them, and who can see whose.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class ServiceRequestTests(AmsApiFactory factory)
{
    private sealed record RequestListItem(
        int Id,
        string RequestNumber,
        string Kind,
        string Subject,
        string Priority,
        string RequesterName,
        string? AssigneeName,
        string Status,
        bool IsClosed);

    private sealed record HistoryEntry(DateTime OccurredOnUtc, string EntryText, string PerformedBy);

    [Fact]
    public async Task Create_ReturnsASequenceBackedNumber()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        string first = await CreateAsync(client, "Printer jams every ten pages");
        string second = await CreateAsync(client, "VPN drops on the Chennai wifi");

        first.ShouldStartWith("TKT-");
        second.ShouldStartWith("TKT-");

        // Distinct because they come from a sequence. Counting rows would hand
        // both requests the same number under any concurrency at all.
        first.ShouldNotBe(second);
    }

    [Fact]
    public async Task Create_ForANewServiceRequest_UsesTheServiceRequestPrefix()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        string number = await CreateAsync(client, "New joiner setup", kind: "NewService");

        // The prefix distinguishes the kinds while the sequence keeps the number
        // unique on its own, so a ticket number can never be mistaken for a
        // service-request number of the same value.
        number.ShouldStartWith("SRQ-");
    }

    [Fact]
    public async Task Create_WritesTheFirstHistoryEntryWithTheRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        string number = await CreateAsync(client, "Mailbox full, needs archiving");

        int requestId = await factory.WithDbAsync(async db =>
            await db.Set<ServiceRequest>()
                .AsNoTracking()
                .Where(request => request.RequestNumber == number)
                .Select(request => request.Id)
                .FirstAsync());

        using HttpResponseMessage response = await client.GetAsync(
            Url($"/api/requests/{requestId}/history"));

        IReadOnlyCollection<HistoryEntry>? history =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<HistoryEntry>>();

        // No ticket may exist with an empty trail. "Who sat on this for three
        // days" is the question this table is for.
        history.ShouldNotBeNull();
        history.ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Create_WithoutASubject_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            new
            {
                kind = "SupportTicket",
                subject = "   ",
                description = (string?)null,
                priority = "Medium",
                assetId = (int?)null,
                onBehalfOfEmployeeId = (int?)null,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithAnUnknownEnumName_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        // Enums cross the wire as names now. An unknown one has to be rejected
        // outright — silently defaulting to the zero value would file a
        // hardware fault as whatever happens to be first in the enum.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            new
            {
                kind = "NotARealKind",
                subject = "Something broke",
                description = (string?)null,
                priority = "Medium",
                assetId = (int?)null,
                onBehalfOfEmployeeId = (int?)null,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task List_ForSomeoneWithoutAssignRights_ShowsOnlyTheirOwnRequests()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        await CreateAsync(admin, "Raised by the administrator");

        using HttpClient employee = await TestUsers.CreateAndSignInAsync(
            factory,
            "desk-employee",
            [TestRoles.Employee],
            allBranches: true,
            employeeCode: "EMP-0177");

        using HttpResponseMessage response = await employee.GetAsync(Url("/api/requests"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<RequestListItem>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<RequestListItem>>();

        rows.ShouldNotBeNull();

        // Narrowed server-side from the token. A client-side filter here would
        // be a display choice presented as a boundary.
        rows.ShouldNotContain(row => row.Subject == "Raised by the administrator");
    }

    [Fact]
    public async Task List_WithOpenOnly_ExcludesClosedStates()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        await CreateAsync(client, "Still open for the open-only filter");

        using HttpResponseMessage response = await client.GetAsync(
            Url("/api/requests?openOnly=true"));

        IReadOnlyCollection<RequestListItem>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<RequestListItem>>();

        rows.ShouldNotBeNull();

        // IsClosedState on the status row is what the filter reads, which is why
        // an administrator can add "Awaiting Vendor" without a release.
        rows.ShouldAllBe(row => !row.IsClosed);
    }

    [Fact]
    public async Task History_ForAnUnknownRequest_ReturnsAnEmptyList()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.GetAsync(
            Url("/api/requests/999999/history"));

        // Empty rather than 404: a request with no history and a request that
        // does not exist are the same answer to a timeline panel, and the
        // caller already knows which id it asked for.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<HistoryEntry>? history =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<HistoryEntry>>();

        history.ShouldNotBeNull();
        history.ShouldBeEmpty();
    }

    private static async Task<string> CreateAsync(
        HttpClient client,
        string subject,
        string kind = "SupportTicket",
        string priority = "Medium")
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            new
            {
                kind,
                subject,
                description = (string?)null,
                priority,
                assetId = (int?)null,
                onBehalfOfEmployeeId = (int?)null,
            });

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<string>())!;
    }

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
