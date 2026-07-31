using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Assets;

/// <summary>
/// The category and status lookups.
/// </summary>
/// <remarks>
/// Both tables were seeded from the start and neither was readable, so the web
/// app hard-coded a category list that had drifted from the database. These
/// exist so a form can offer what actually exists.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class AssetLookupTests(AmsApiFactory factory)
{
    private sealed record CategoryRow(int Id, string CategoryName, int? ParentCategoryId);

    private sealed record StatusRow(int Id, string StatusName, bool IsTerminal);

    [Fact]
    public async Task Categories_ReturnEverySeededCategory()
    {
        using HttpClient client = await SignInAsync("lookup-categories");

        using HttpResponseMessage response = await client.GetAsync(Url("/api/assets/categories"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<CategoryRow>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<CategoryRow>>();

        rows.ShouldNotBeNull();
        rows.ShouldNotBeEmpty();

        int seeded = await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>().CountAsync(category => category.IsActive));

        rows.Count.ShouldBe(seeded);
    }

    [Fact]
    public async Task Categories_OmitInactiveOnes()
    {
        int retiredId = await factory.WithDbAsync(async db =>
        {
            AssetCategory retired = new() { CategoryName = "Fixture Retired Category", IsActive = false };

            db.Add(retired);
            await db.SaveChangesAsync();

            return retired.Id;
        });

        using HttpClient client = await SignInAsync("lookup-inactive-category");

        IReadOnlyCollection<CategoryRow>? rows = await client
            .GetFromJsonAsync<IReadOnlyCollection<CategoryRow>>(Url("/api/assets/categories"));

        rows.ShouldNotBeNull();

        // Offering a retired category on a new asset undoes the retirement.
        rows.ShouldNotContain(row => row.Id == retiredId);
    }

    [Fact]
    public async Task Statuses_SayWhichAreTerminal()
    {
        using HttpClient client = await SignInAsync("lookup-statuses");

        IReadOnlyCollection<StatusRow>? rows = await client
            .GetFromJsonAsync<IReadOnlyCollection<StatusRow>>(Url("/api/assets/statuses"));

        rows.ShouldNotBeNull();
        rows.ShouldNotBeEmpty();

        // A client needs this to decide what to offer: there is no action to
        // take on a scrapped asset, and a form that lets somebody pick one
        // produces a request the server refuses.
        rows.ShouldContain(row => row.StatusName == "Scrapped" && row.IsTerminal);
        rows.ShouldContain(row => row.StatusName == "In Stock" && !row.IsTerminal);
    }

    [Fact]
    public async Task Lookups_WithoutAssetView_AreForbidden()
    {
        using HttpClient viewer = await SignInAsync(
            "lookup-forbidden",
            denied: [AMS.Api.Common.Auth.Capabilities.AssetView]);

        using HttpResponseMessage response = await viewer.GetAsync(Url("/api/assets/categories"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private Task<HttpClient> SignInAsync(string username, IReadOnlyCollection<string>? denied = null) =>
        TestUsers.CreateAndSignInAsync(
            factory,
            username,
            [TestRoles.SuperAdmin],
            allBranches: true,
            denied: denied);

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
