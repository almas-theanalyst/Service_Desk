using System.Net;
using System.Net.Http.Json;
using AMS.Api.Common.Auth;
using AMS.IntegrationTests.Infrastructure;
using Shouldly;

namespace AMS.IntegrationTests.Authorization;

/// <summary>
/// That every guarded endpoint actually refuses.
/// </summary>
/// <remarks>
/// The capability policy provider builds policies on demand from any name, so a
/// misspelled constant produces a policy nobody holds rather than an error at
/// startup — it fails closed, but silently. These tests are what notices.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class CapabilityEnforcementTests(AmsApiFactory factory)
{
    /// <summary>Every guarded route, with a verb that reaches it.</summary>
    public static TheoryData<string> GuardedEndpoints
    {
        get
        {
            TheoryData<string> data = new();

            foreach (string route in new[]
            {
                "/api/assets",
                "/api/allocations",
                "/api/allocations/pending",
                "/api/organization/locations",
                "/api/organization/departments",
                "/api/organization/vendors",
                "/api/organization/employees",
                "/api/movements",
                "/api/transfers",
                "/api/requests",
                "/api/contracts",
                "/api/verification/assets",
                "/api/devices",
                "/api/devices/discovered",
                "/api/sap/logs",
                "/api/sap/summary",
                "/api/reports/dashboard",
                "/api/reports/ageing",
                "/api/reports/unmapped",
                "/api/reports/expiry-due",
                "/api/identity/roles",
                "/api/identity/capabilities",
                "/api/notifications",
            })
            {
                data.Add(route);
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(GuardedEndpoints))]
    public async Task Endpoint_WithoutAToken_ReturnsUnauthorized(string route)
    {
        using HttpClient client = factory.CreateAnonymousClient();

        using HttpResponseMessage response = await client.GetAsync(new Uri(route, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Theory]
    [MemberData(nameof(GuardedEndpoints))]
    public async Task Endpoint_WithAGarbageToken_ReturnsUnauthorized(string route)
    {
        using HttpClient client = factory.CreateAnonymousClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", "not.a.real.token");

        using HttpResponseMessage response = await client.GetAsync(new Uri(route, UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Endpoint_WithAValidTokenLackingTheCapability_ReturnsForbidden()
    {
        // An Employee holds allocation.view and request.view and nothing else.
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "cap-employee",
            [TestRoles.Employee],
            allBranches: true);

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/contracts", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Endpoint_WithTheCapability_Succeeds()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "cap-contract-manager",
            [TestRoles.Employee],
            allBranches: true,
            granted: [Capabilities.ContractManage]);

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/contracts", UriKind.Relative));

        // The same route, the same role, one per-user grant apart. This is the
        // pair that proves the capability is what is being checked — not the
        // role, and not authentication alone.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Endpoint_WhenTheCapabilityIsDeniedPerUser_ReturnsForbiddenDespiteTheRole()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "cap-denied-admin",
            [TestRoles.SuperAdmin],
            allBranches: true,
            denied: [Capabilities.ReportView]);

        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/reports/dashboard", UriKind.Relative));

        // A SuperAdmin, refused. Deny beats the role, all the way through the
        // token to the endpoint.
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Endpoint_WhenTheRoleIsWidenedByASecondRole_Succeeds()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory,
            "cap-two-roles",
            [TestRoles.Employee, TestRoles.Technician],
            allBranches: true);

        // asset.view comes from Technician only. The Employee role alone would
        // be refused here.
        using HttpResponseMessage response = await client.GetAsync(
            new Uri("/api/assets", UriKind.Relative));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task AgentEndpoints_AreNotReachableWithAUserToken()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        // A SuperAdmin bearer token is not an agent key. The agent routes are
        // guarded by a different mechanism entirely, and the most privileged
        // user in the system still does not satisfy it.
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            new Uri("/api/agent/heartbeat", UriKind.Relative),
            new
            {
                hostname = "LT-TEST-01",
                cpuPercent = 10m,
                memoryPercent = 20m,
                systemDrivePercent = 30m,
                uptimeHours = 4,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }
}
