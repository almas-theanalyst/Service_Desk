using System.Net;
using System.Net.Http.Json;
using AMS.Api.Modules.Assets.Domain;
using AMS.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace AMS.IntegrationTests.Assets;

/// <summary>Defining custom fields and storing values against assets.</summary>
[Collection(ApiCollectionDefinition.Name)]
public sealed class CustomFieldTests(AmsApiFactory factory)
{
    private sealed record CustomFieldDetail(
        int Id,
        int AssetCategoryId,
        string FieldName,
        string DisplayLabel,
        string FieldType,
        bool IsRequired,
        IReadOnlyCollection<string> Options);

    [Fact]
    public async Task List_ReturnsTheSeededReferenceDefinitions()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.GetAsync(Url("/api/assets/custom-fields"));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        IReadOnlyCollection<CustomFieldDetail>? fields =
            await response.Content.ReadFromJsonAsync<IReadOnlyCollection<CustomFieldDetail>>();

        fields.ShouldNotBeNull();

        // Reference data, seeded in every environment — the agent writes this
        // field on every laptop and a deployment without it drops the value.
        fields.ShouldContain(field => field.FieldName == "battery_health");
    }

    [Fact]
    public async Task Create_ThenSetAValue_StoresBothTheTextAndTheTypedColumn()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Desktop");

        await CreateFieldAsync(client, categoryId, "warranty_months", "Warranty months", "Number");

        int assetId = await ArrangeAssetAsync("CF-VALUE", "Desktop");

        using HttpResponseMessage set = await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["warranty_months"] = "36" } });

        set.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        await factory.WithDbAsync(async db =>
        {
            AssetCustomValue value = await db.Set<AssetCustomValue>()
                .AsNoTracking()
                .FirstAsync(row => row.AssetId == assetId);

            value.Value.ShouldBe("36");

            // The typed slot is the point of the whole design — a report
            // filtering "under 24 months" needs a number, not text.
            value.ValueNumber.ShouldBe(36m);

            return true;
        });
    }

    [Fact]
    public async Task SetValue_Twice_UpdatesRatherThanDuplicating()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Network");
        await CreateFieldAsync(client, categoryId, "port_count", "Port count", "Number");

        int assetId = await ArrangeAssetAsync("CF-UPSERT", "Network");

        await SetValueAsync(client, assetId, "port_count", "24");
        await SetValueAsync(client, assetId, "port_count", "48");

        await factory.WithDbAsync(async db =>
        {
            List<AssetCustomValue> rows = await db.Set<AssetCustomValue>()
                .AsNoTracking()
                .Where(row => row.AssetId == assetId)
                .ToListAsync();

            // One row, updated. The unique index would have caught a second
            // insert, but the upsert should never get that far.
            rows.Count.ShouldBe(1);
            rows[0].ValueNumber.ShouldBe(48m);

            return true;
        });
    }

    [Fact]
    public async Task Create_WithADuplicateNameInTheSameCategory_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Printer");

        await CreateFieldAsync(client, categoryId, "duplex_unit", "Duplex unit", "Boolean");

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url("/api/assets/custom-fields"),
            NewField(categoryId, "duplex_unit", "Duplex unit again", "Boolean"));

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Create_WithAMaximumBelowTheMinimum_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Laptop");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets/custom-fields"),
            new
            {
                assetCategoryId = categoryId,
                fieldName = "backwards_range",
                displayLabel = "Backwards",
                fieldType = "Number",
                isRequired = false,
                minValue = 100m,
                maxValue = 10m,
                validationRegex = (string?)null,
                displayOrder = 9,
            });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Create_ForAnUnknownCategory_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets/custom-fields"),
            NewField(999999, "orphan_field", "Orphan", "Text"));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Create_WithoutTheManageCapability_ReturnsForbidden()
    {
        using HttpClient client = await TestUsers.CreateAndSignInAsync(
            factory, "cf-technician", [TestRoles.Technician], allBranches: true);

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets/custom-fields"),
            NewField(await CategoryIdAsync("Laptop"), "sneaky_field", "Sneaky", "Text"));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task SetValue_ThatFailsValidation_ReturnsBadRequestNamingTheField()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int assetId = await ArrangeAssetAsync("CF-INVALID", "Laptop");

        // battery_health is a seeded Percentage. 5000 is a unit mistake.
        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["battery_health"] = "5000" } });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        string body = await response.Content.ReadAsStringAsync();

        body.ShouldContain("Battery health");
    }

    [Fact]
    public async Task SetValue_ForAFieldOnAnotherCategory_IsRejected()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        // rack_position belongs to Server. Setting it on a laptop must fail —
        // categories are what make the form mean anything.
        int assetId = await ArrangeAssetAsync("CF-WRONG-CATEGORY", "Laptop");

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["rack_position"] = "R12-U04" } });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task SetValue_ForAnUnknownAsset_ReturnsNotFound()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url("/api/assets/999999/custom-values"),
            new { values = new Dictionary<string, string?> { ["battery_health"] = "90" } });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task SetValue_ForAnAssetOutsideTheCallersBranches_ReadsAsNotFound()
    {
        using HttpClient admin = await factory.CreateAdminClientAsync();

        int assetId = await ArrangeAssetAsync("CF-OTHER-BRANCH", "Laptop", useSecondBranch: true);

        int firstBranch = await factory.WithDbAsync(async db =>
            await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .FirstAsync());

        using HttpClient scoped = await TestUsers.CreateAndSignInAsync(
            factory, "cf-scoped", [TestRoles.BranchAdmin], branchIds: [firstBranch]);

        using HttpResponseMessage response = await scoped.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["battery_health"] = "80" } });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Retire_Twice_ReturnsConflict()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Monitor");
        int fieldId = await CreateFieldAsync(client, categoryId, "retire_me", "Retire me", "Text");

        using HttpResponseMessage first = await client.PostAsJsonAsync(
            Url($"/api/assets/custom-fields/{fieldId}/retire"), new { });

        first.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using HttpResponseMessage second = await client.PostAsJsonAsync(
            Url($"/api/assets/custom-fields/{fieldId}/retire"), new { });

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task AddOption_ToANonDropdownField_ReturnsBadRequest()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Server");
        int fieldId = await CreateFieldAsync(client, categoryId, "psu_watts", "PSU watts", "Number");

        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url($"/api/assets/custom-fields/{fieldId}/options"),
            new { optionValue = "750W", displayOrder = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Dropdown_WithOptions_AcceptsOneAndRejectsAnother()
    {
        using HttpClient client = await factory.CreateAdminClientAsync();

        int categoryId = await CategoryIdAsync("Laptop");
        int fieldId = await CreateFieldAsync(client, categoryId, "battery_type", "Battery type", "Dropdown");

        await client.PostAsJsonAsync(
            Url($"/api/assets/custom-fields/{fieldId}/options"),
            new { optionValue = "Li-ion", displayOrder = 1 });

        int assetId = await ArrangeAssetAsync("CF-DROPDOWN", "Laptop");

        (await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["battery_type"] = "Li-ion" } }))
            .StatusCode.ShouldBe(HttpStatusCode.NoContent);

        (await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { ["battery_type"] = "Plutonium" } }))
            .StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static async Task<int> CreateFieldAsync(
        HttpClient client,
        int categoryId,
        string fieldName,
        string label,
        string type)
    {
        using HttpResponseMessage response = await client.PostAsJsonAsync(
            Url("/api/assets/custom-fields"),
            NewField(categoryId, fieldName, label, type));

        response.EnsureSuccessStatusCode();

        CustomFieldDetail? created = await response.Content.ReadFromJsonAsync<CustomFieldDetail>();

        return created!.Id;
    }

    private static object NewField(int categoryId, string fieldName, string label, string type) => new
    {
        assetCategoryId = categoryId,
        fieldName,
        displayLabel = label,
        fieldType = type,
        isRequired = false,
        minValue = (decimal?)null,
        maxValue = (decimal?)null,
        validationRegex = (string?)null,
        displayOrder = 5,
    };

    private static async Task SetValueAsync(HttpClient client, int assetId, string field, string value)
    {
        using HttpResponseMessage response = await client.PutAsJsonAsync(
            Url($"/api/assets/{assetId}/custom-values"),
            new { values = new Dictionary<string, string?> { [field] = value } });

        response.EnsureSuccessStatusCode();
    }

    private async Task<int> CategoryIdAsync(string name) =>
        await factory.WithDbAsync(async db =>
            await db.Set<AssetCategory>()
                .Where(category => category.CategoryName == name)
                .Select(category => category.Id)
                .FirstAsync());

    private async Task<int> ArrangeAssetAsync(string number, string category, bool useSecondBranch = false) =>
        await factory.WithDbAsync(async db =>
        {
            Asset? existing = await db.Set<Asset>().FirstOrDefaultAsync(asset => asset.AssetNumber == number);

            if (existing is not null)
            {
                return existing.Id;
            }

            List<int> branches = await db.Set<AMS.Api.Modules.Organization.Domain.Location>()
                .OrderBy(location => location.Id)
                .Select(location => location.Id)
                .Take(2)
                .ToListAsync();

            Asset asset = new()
            {
                AssetNumber = number,
                AssetName = $"Custom field fixture {number}",
                AssetCategoryId = await db.Set<AssetCategory>()
                    .Where(row => row.CategoryName == category)
                    .Select(row => row.Id)
                    .FirstAsync(),
                AssetStatusId = await db.Set<AssetStatus>()
                    .Where(row => row.StatusName == "In Stock")
                    .Select(row => row.Id)
                    .FirstAsync(),
                CurrentLocationId = useSecondBranch ? branches[1] : branches[0],
            };

            db.Add(asset);
            await db.SaveChangesAsync();

            return asset.Id;
        });

    private static Uri Url(string path) => new(path, UriKind.Relative);
}
