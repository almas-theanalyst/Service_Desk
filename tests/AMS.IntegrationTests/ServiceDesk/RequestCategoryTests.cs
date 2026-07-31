using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.ServiceDesk.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.ServiceDesk;

/// <summary>
/// Ticket classification.
/// </summary>
/// <remarks>
/// The tables were seeded long before anything could read them, so a ticket
/// could never carry a category and every report grouping on one would have been
/// empty. These cover the lookup and the rule that keeps the two columns
/// consistent with each other.
/// </remarks>
[Collection(ApiCollectionDefinition.Name)]
public sealed class RequestCategoryTests(AmsApiFactory factory)
{
    private sealed record SubCategoryRow(int Id, string SubCategoryName);

    private sealed record CategoryRow(
        int Id,
        string CategoryName,
        IReadOnlyCollection<SubCategoryRow> SubCategories);

    [Fact]
    public async Task List_ReturnsSeededCategoriesWithTheirSubcategories()
    {
        using HttpClient client = await SignInAsync("category-list");

        using HttpResponseMessage response = await client.GetAsync(Url("/api/requests/categories"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<CategoryRow>? rows =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<CategoryRow>>();

        rows.ShouldNotBeNull();
        rows.ShouldNotBeEmpty();

        // The form needs the whole tree in one call to populate a dependent
        // dropdown without the second one lagging the first.
        rows.ShouldContain(row => row.SubCategories.Count > 0);
    }

    [Fact]
    public async Task List_OmitsRetiredCategories()
    {
        int retiredId = await factory.WithDbAsync(async db =>
        {
            RequestCategory retired = new() { CategoryName = "Fixture Retired Category", IsActive = false };

            db.Add(retired);
            await db.SaveChangesAsync();

            return retired.Id;
        });

        using HttpClient client = await SignInAsync("category-retired");

        IReadOnlyCollection<CategoryRow>? rows = await client
            .GetFromJsonAsync<IReadOnlyCollection<CategoryRow>>(Url("/api/requests/categories"));

        rows.ShouldNotBeNull();

        // Deactivated rather than deleted so existing tickets stay readable —
        // but offering it on a new ticket would undo the retirement.
        rows.ShouldNotContain(row => row.Id == retiredId);
    }

    [Fact]
    public async Task Create_StoresTheCategoryAndSubcategoryOnTheTicket()
    {
        (int categoryId, int subCategoryId) = await ArrangeCategoryAsync("Fixture Hardware");

        using HttpClient client = await SignInAsync("category-create-ticket");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            NewTicket("Classified ticket", categoryId, subCategoryId));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        string? number = await response.Content.ReadFromJsonAsync<string>();

        number.ShouldNotBeNullOrWhiteSpace();

        await factory.WithDbAsync(async db =>
        {
            ServiceRequest ticket = await db.Set<ServiceRequest>()
                .AsNoTracking()
                .FirstAsync(row => row.RequestNumber == number);

            ticket.RequestCategoryId.ShouldBe(categoryId);
            ticket.RequestSubCategoryId.ShouldBe(subCategoryId);

            return true;
        });
    }

    [Fact]
    public async Task Create_WithASubcategoryFromAnotherCategory_ReturnsBadRequest()
    {
        (int firstCategoryId, _) = await ArrangeCategoryAsync("Fixture Mismatch A");
        (_, int foreignSubCategoryId) = await ArrangeCategoryAsync("Fixture Mismatch B");

        using HttpClient client = await SignInAsync("category-mismatch");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            NewTicket("Mismatched ticket", firstCategoryId, foreignSubCategoryId));

        // Otherwise the ticket is classified as two unrelated things at once and
        // every report grouping on either column disagrees with the other.
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithARetiredCategory_ReturnsBadRequest()
    {
        int retiredId = await factory.WithDbAsync(async db =>
        {
            RequestCategory retired = new() { CategoryName = "Fixture Retired For Ticket", IsActive = false };

            db.Add(retired);
            await db.SaveChangesAsync();

            return retired.Id;
        });

        using HttpClient client = await SignInAsync("category-retired-ticket");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            NewTicket("Retired category ticket", retiredId, null));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_WithNoCategory_StillWorks()
    {
        using HttpClient client = await SignInAsync("category-optional");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/requests"),
            NewTicket("Unclassified ticket", null, null));

        // Classification is optional on purpose: somebody reporting a broken
        // laptop at 8am should not be blocked on picking the right taxonomy.
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    private Task<(int CategoryId, int SubCategoryId)> ArrangeCategoryAsync(string name) =>
        factory.WithDbAsync(async db =>
        {
            RequestCategory? existing = await db.Set<RequestCategory>()
                .FirstOrDefaultAsync(row => row.CategoryName == name);

            if (existing is null)
            {
                existing = new RequestCategory { CategoryName = name, IsActive = true };

                db.Add(existing);
                await db.SaveChangesAsync();
            }

            RequestSubCategory? sub = await db.Set<RequestSubCategory>()
                .FirstOrDefaultAsync(row => row.RequestCategoryId == existing.Id);

            if (sub is null)
            {
                sub = new RequestSubCategory
                {
                    RequestCategoryId = existing.Id,
                    SubCategoryName = $"{name} detail",
                    IsActive = true,
                };

                db.Add(sub);
                await db.SaveChangesAsync();
            }

            return (existing.Id, sub.Id);
        });

    private Task<HttpClient> SignInAsync(string username) =>
        TestUsers.CreateAndSignInAsync(factory, username, [TestRoles.SuperAdmin], allBranches: true);

    private static object NewTicket(string subject, int? categoryId, int? subCategoryId) => new
    {
        kind = "SupportTicket",
        subject,
        description = "Raised by the category fixture.",
        priority = "Medium",
        assetId = (int?)null,
        onBehalfOfEmployeeId = (int?)null,
        requestCategoryId = categoryId,
        requestSubCategoryId = subCategoryId,
    };

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
