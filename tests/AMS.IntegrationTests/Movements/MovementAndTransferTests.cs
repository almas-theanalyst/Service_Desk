using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Movements;

/// <summary>Despatching and receiving shipments, and deciding transfers.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class MovementAndTransferTests(AmsApiFactory factory)
{
    private sealed record CreatedMovement(int Id, int AssetId, int FromLocationId, int ToLocationId);

    private sealed record NotificationItem(long Id, string Text, string? DeepLink, bool IsRead);

    // ---------- despatch ----------

    [Fact]
    public async Task Create_PutsTheAssetInTransitWithoutMovingItsBranch()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int from, int to) = await ArrangeShippableAssetAsync("MV-CREATE");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, to));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        var asset = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(row => row.Id == assetId)
                .Select(row => new { row.CurrentLocationId, StatusName = row.AssetStatus!.StatusName })
                .FirstAsync());

        asset.StatusName.ShouldBe("In Transit");

        // Still at the origin. An asset that has left but not arrived is at
        // neither end, and marking it arrived on despatch makes it findable
        // somewhere it is not.
        asset.CurrentLocationId.ShouldBe(from);
    }

    [Fact]
    public async Task Receive_MovesTheBranchAndClosesTheShipment()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int to) = await ArrangeShippableAssetAsync("MV-RECEIVE");

        CreatedMovement movement = await CreateMovementAsync(client, assetId, to);

        (await client.PostAsJsonAsync(Url($"/api/movements/{movement.Id}/receive"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        int? branch = await factory.WithDbAsync(async db =>
            await db.Set<Asset>()
                .AsNoTracking()
                .Where(row => row.Id == assetId)
                .Select(row => row.CurrentLocationId)
                .FirstAsync());

        branch.ShouldBe(to);
    }

    [Fact]
    public async Task Create_ToTheBranchItIsAlreadyAt_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int from, _) = await ArrangeShippableAssetAsync("MV-SAME-BRANCH");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, from));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int to) = await ArrangeShippableAssetAsync("MV-DOUBLE-SHIP");

        await CreateMovementAsync(client, assetId, to);

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, to));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_ForAnAllocatedAsset_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int to) = await ArrangeShippableAssetAsync("MV-ALLOCATED");

        int employeeId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .Select(employee => employee.Id).FirstAsync());

        await factory.WithDbAsync(async db =>
        {
            Asset asset = await db.Set<Asset>().FirstAsync(row => row.Id == assetId);
            asset.CurrentEmployeeId = employeeId;

            return await db.SaveChangesAsync();
        });

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, to));

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_FromABranchTheCallerCannotReach_ReadsAsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int assetId, int from, int to) = await ArrangeShippableAssetAsync("MV-FOREIGN", useSecondBranch: true);

        // Scoped to the *destination*, not the origin. Pulling assets towards
        // yourself is not a transfer.
        using HttpClient destinationAdmin = await TestUsers.CreateAndSignInAsync(
            factory, "mv-destination-admin", [TestRoles.BranchAdmin], branchIds: [to]);

        using HttpResponseMessage response = await destinationAdmin.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, to));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_ToAnUnknownBranch_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, _) = await ArrangeShippableAssetAsync("MV-NO-DESTINATION");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, 999999));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithoutTheCreateCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "mv-technician", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(1, 1));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Receive_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int to) = await ArrangeShippableAssetAsync("MV-RECEIVE-TWICE");

        CreatedMovement movement = await CreateMovementAsync(client, assetId, to);

        await client.PostAsJsonAsync(Url($"/api/movements/{movement.Id}/receive"), new { });

        (await client.PostAsJsonAsync(Url($"/api/movements/{movement.Id}/receive"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    // ---------- transfer decisions ----------

    [Fact]
    public async Task RejectTransfer_WithoutRemarks_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int transferId = await CreateTransferAsync(client, "TR-REJECT-BLANK");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/transfers/{transferId}/reject"), new { remarks = (string?)null });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task RejectTransfer_WithRemarks_Succeeds_AndCannotBeCompleted()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int transferId = await CreateTransferAsync(client, "TR-REJECT");

        (await client.PostAsJsonAsync(
            Url($"/api/transfers/{transferId}/reject"),
            new { remarks = "Destination has no space" }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/complete"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task CancelTransfer_WhilePending_Succeeds()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int transferId = await CreateTransferAsync(client, "TR-CANCEL");

        (await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/cancel"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task CancelTransfer_AfterApproval_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int transferId = await CreateTransferAsync(client, "TR-CANCEL-LATE");

        await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/approve"), new { });

        // Once approved it is somebody else's decision to unwind — a rejection
        // or a transfer back, not a quiet cancel.
        (await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/cancel"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task RejectTransfer_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int transferId = await CreateTransferAsync(client, "TR-REJECT-TWICE");

        await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/reject"), new { remarks = "First" });

        (await client.PostAsJsonAsync(Url($"/api/transfers/{transferId}/reject"), new { remarks = "Second" }))
            .StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    // ---------- notifications ----------

    [Fact]
    public async Task ApprovingAnAllocation_NotifiesTheHolder()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        (int assetId, string employeeCode, int employeeId) = await ArrangeAssetAndEmployeeAsync("NOTIFY-ALLOC");

        // The holder needs an account for there to be anybody to tell.
        using HttpClient holder = await TestUsers.CreateAndSignInAsync(
            factory, "notify-holder", [TestRoles.Employee], allBranches: true, employeeCode: employeeCode);

        await admin.PostAsJsonAsync(
            Url("/api/allocations/requests"),
            new { assetId, employeeId, expectedReturnDate = (DateOnly?)null });

        int approvalId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Allocations.Domain.AssetAllocationApproval>()
                .Where(row => row.AssetId == assetId)
                .OrderByDescending(row => row.Id)
                .Select(row => row.Id)
                .FirstAsync());

        (await admin.PostAsJsonAsync(Url($"/api/allocations/requests/{approvalId}/approve"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        IReadOnlyCollection<NotificationItem>? notifications =
            await (await holder.GetAsync(Url("/api/notifications")))
                .Content.ReadFromJsonAsync<IReadOnlyCollection<NotificationItem>>();

        // Nothing in the system wrote a notification before this commit — the
        // bell was permanently empty.
        notifications.ShouldNotBeNull();
        notifications.ShouldContain(item => item.DeepLink == $"/assets/{assetId}");
    }

    [Fact]
    public async Task ApprovingForAnEmployeeWithNoAccount_StillSucceeds()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        // No login for this person. There is nobody to notify, and that must not
        // fail the allocation.
        (int assetId, _, int employeeId) = await ArrangeAssetAndEmployeeAsync("NOTIFY-NO-ACCOUNT");

        await admin.PostAsJsonAsync(
            Url("/api/allocations/requests"),
            new { assetId, employeeId, expectedReturnDate = (DateOnly?)null });

        int approvalId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Allocations.Domain.AssetAllocationApproval>()
                .Where(row => row.AssetId == assetId)
                .OrderByDescending(row => row.Id)
                .Select(row => row.Id)
                .FirstAsync());

        (await admin.PostAsJsonAsync(Url($"/api/allocations/requests/{approvalId}/approve"), new { }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    // ---------- helpers ----------

    [Fact]
    public async Task List_ForABranchTransfer_NamesBothBranches()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, int from, int to) = await ArrangeShippableAssetAsync("MT-LIST-BRANCH");

        await RaiseTransferAsync(client, assetId, "Branch", toLocationId: to);

        TransferListItem row = await FindTransferAsync(client, assetId);

        (string fromName, string toName) = await BranchNamesAsync(from, to);

        // The register's whole job on this row: where the asset is leaving and
        // where it is going. Two identical dashes would make it unreviewable.
        row.From.ShouldBe(fromName);
        row.To.ShouldBe(toName);
    }

    [Fact]
    public async Task List_ForAnEmployeeTransfer_NamesTheEmployee()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int employeeId) = await ArrangeAssetAndEmployeeAsync("MT-LIST-EMP");

        await RaiseTransferAsync(client, assetId, "Employee", toEmployeeId: employeeId);

        TransferListItem row = await FindTransferAsync(client, assetId);

        string employeeName = await EmployeeNameAsync(employeeId);

        row.To.ShouldBe(employeeName);
    }

    [Fact]
    public async Task List_ForADepartmentTransfer_NamesTheDepartment()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, _) = await ArrangeShippableAssetAsync("MT-LIST-DEPT");

        (int departmentId, string departmentName) = await FirstDepartmentAsync();

        await RaiseTransferAsync(client, assetId, "Department", toDepartmentId: departmentId);

        TransferListItem row = await FindTransferAsync(client, assetId);

        // This rendered "—" at both ends until the department port existed, so
        // the person approving a department transfer could not see where the
        // asset was going.
        row.To.ShouldBe(departmentName);
    }

    [Fact]
    public async Task List_ForACostCentreTransfer_ShowsTheCostCentreItself()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, _) = await ArrangeShippableAssetAsync("MT-LIST-CC");

        await RaiseTransferAsync(client, assetId, "CostCenter", toCostCenter: "CC-4021");

        TransferListItem row = await FindTransferAsync(client, assetId);

        // A cost centre is a free-text code with no table behind it, so the
        // value stored is the value shown.
        row.To.ShouldBe("CC-4021");
    }

    [Fact]
    public async Task List_ForATransferWithNoOrigin_ShowsADashRatherThanBlank()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, _) = await ArrangeShippableAssetAsync("MT-LIST-NOFROM");

        await RaiseTransferAsync(client, assetId, "CostCenter", toCostCenter: "CC-5000");

        TransferListItem row = await FindTransferAsync(client, assetId);

        // An asset that was never assigned a cost centre has no origin. A blank
        // cell reads as data somebody should go and find; a dash says there is
        // none.
        row.From.ShouldBe("—");
    }

    [Fact]
    public async Task List_NamesTheAssetOnEveryRow()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        (int assetId, _, int to) = await ArrangeShippableAssetAsync("MT-LIST-ASSET");

        await RaiseTransferAsync(client, assetId, "Branch", toLocationId: to);

        TransferListItem row = await FindTransferAsync(client, assetId);

        row.AssetNumber.ShouldBe("MT-LIST-ASSET");
        row.TransferType.ShouldBe("Branch");
        row.Status.ShouldBe("Requested");
    }

    private static object NewMovement(int assetId, int toLocationId) => new
    {
        assetId,
        toLocationId,
        movementType = "Transfer",
        courierName = "BlueDart",
        trackingNumber = "BD00001",
        challanNumber = (string?)null,
        remarks = (string?)null,
    };

    private static async Task<CreatedMovement> CreateMovementAsync(HttpClient client, int assetId, int to)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/movements"), NewMovement(assetId, to));

        response.EnsureSuccessStatusCode();

        return (await response.Content.ReadFromJsonAsync<CreatedMovement>())!;
    }

    private async Task<int> CreateTransferAsync(HttpClient client, string assetNumber)
    {
        (int assetId, _, int to) = await ArrangeShippableAssetAsync(assetNumber);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/transfers"),
            new
            {
                assetId,
                transferType = "Branch",
                toEmployeeId = (int?)null,
                toDepartmentId = (int?)null,
                toLocationId = to,
                toCostCenter = (string?)null,
                remarks = (string?)null,
            });

        response.EnsureSuccessStatusCode();

        return await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Transfers.Domain.AssetTransferRequest>()
                .Where(row => row.AssetId == assetId)
                .OrderByDescending(row => row.Id)
                .Select(row => row.Id)
                .FirstAsync());
    }

    private async Task<(int AssetId, int From, int To)> ArrangeShippableAssetAsync(
        string number,
        bool useSecondBranch = false) =>
        await factory.WithDbAsync(async db =>
        {
            List<int> branches = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync();

            int from = useSecondBranch ? branches[1] : branches[0];
            int to = useSecondBranch ? branches[0] : branches[1];

            Asset? existing = await db.Set<Asset>().FirstOrDefaultAsync(asset => asset.AssetNumber == number);

            if (existing is not null)
            {
                return (existing.Id, from, to);
            }

            Asset asset = new()
            {
                AssetNumber = number,
                AssetName = $"Movement fixture {number}",
                AssetCategoryId = await db.Set<AssetCategory>().Select(row => row.Id).FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock").Select(row => row.Id).FirstAsync(),
                CurrentLocationId = from,
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return (asset.Id, from, to);
        });

    private async Task<(int AssetId, string EmployeeCode, int EmployeeId)> ArrangeAssetAndEmployeeAsync(string number)
    {
        (int assetId, _, _) = await ArrangeShippableAssetAsync(number);

        return await factory.WithDbAsync(async db =>
        {
            string code = $"EMP-{number}";

            AMS.Api.Modules.Organization.Domain.Employee? employee = await db
                .Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .FirstOrDefaultAsync(row => row.EmployeeCode == code);

            if (employee is null)
            {
                employee = new AMS.Api.Modules.Organization.Domain.Employee
                {
                    EmployeeCode = code,
                    FullName = $"Holder {number}",
                    LocationId = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                        .Select(row => row.Id).FirstAsync(),
                };

                db.Add(employee);
                await db.SaveChangesAsync();
            }

            return (assetId, code, employee.Id);
        });
    }

    private sealed record TransferListItem(
        int Id,
        string AssetNumber,
        string AssetName,
        string TransferType,
        string From,
        string To,
        string Status,
        DateTime RequestedOnUtc);

    private async Task RaiseTransferAsync(
        HttpClient client,
        int assetId,
        string transferType,
        int? toEmployeeId = null,
        int? toDepartmentId = null,
        int? toLocationId = null,
        string? toCostCenter = null)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/transfers"),
            new
            {
                assetId,
                transferType,
                toEmployeeId,
                toDepartmentId,
                toLocationId,
                toCostCenter,
                remarks = (string?)null,
            });

        response.EnsureSuccessStatusCode();
    }

    private async Task<TransferListItem> FindTransferAsync(HttpClient client, int assetId)
    {
        int transferId = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Transfers.Domain.AssetTransferRequest>()
                .Where(row => row.AssetId == assetId)
                .OrderByDescending(row => row.Id)
                .Select(row => row.Id)
                .FirstAsync());

        using HttpResponseMessage response = await client.GetAsync(Url("/api/transfers"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<TransferListItem>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<TransferListItem>>();

        rows.ShouldNotBeNull();

        return rows.First(row => row.Id == transferId);
    }

    private async Task<(string From, string To)> BranchNamesAsync(int from, int to) =>
        await factory.WithDbAsync(async db => (
            await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .Where(location => location.Id == from)
                .Select(location => location.LocationName)
                .FirstAsync(),
            await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .Where(location => location.Id == to)
                .Select(location => location.LocationName)
                .FirstAsync()));

    private async Task<string> EmployeeNameAsync(int employeeId) =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Employee>()
                .Where(employee => employee.Id == employeeId)
                .Select(employee => employee.FullName)
                .FirstAsync());

    private async Task<(int Id, string Name)> FirstDepartmentAsync() =>
        await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Department>()
                .OrderBy(department => department.Id)
                .Select(department => new ValueTuple<int, string>(department.Id, department.DepartmentName))
                .FirstAsync());

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
