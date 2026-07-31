using AMS.Api.Common.Abstractions;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Organization.Contracts;
using Microsoft.EntityFrameworkCore;

namespace AMS.Api.Modules.Assets.Data;

/// <summary>
/// Categories and statuses, plus the demonstration register.
/// </summary>
/// <remarks>
/// The statuses are reference data, not samples. <c>AssetStateWrites</c> resolves
/// them by name, so a missing "In Stock" row makes every asset return throw —
/// which is why they seed in every environment while the twelve assets do not.
/// </remarks>
internal sealed class AssetsSeeder(IClock clock, ILocationLookup locations, IEmployeeLookup employees) : IModuleSeeder
{
    public int Order => 20;

    public async Task SeedAsync(AmsDbContext db, bool includeSampleData, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);

        await SeedStatusesAsync(db, cancellationToken).ConfigureAwait(false);
        await SeedCategoriesAsync(db, cancellationToken).ConfigureAwait(false);

        if (!includeSampleData || await db.Set<Asset>().AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        await SeedRegisterAsync(db, cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedStatusesAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        HashSet<string> existing = [.. await db.Set<AssetStatus>()
            .Select(status => status.StatusName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        (string Name, bool Terminal, int Order)[] statuses =
        [
            ("In Stock", false, 1), ("Allocated", false, 2), ("In Transit", false, 3),
            ("Under Repair", false, 4), ("Missing", false, 5),
            ("Scrapped", true, 6), ("Disposed", true, 7),
        ];

        foreach ((string name, bool terminal, int order) in statuses.Where(row => !existing.Contains(row.Name)))
        {
            db.Add(new AssetStatus { StatusName = name, IsTerminal = terminal, DisplayOrder = order });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task SeedCategoriesAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        HashSet<string> existing = [.. await db.Set<AssetCategory>()
            .Select(category => category.CategoryName)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        string[] categories = ["Laptop", "Desktop", "Monitor", "Printer", "Server", "Network"];

        foreach (string category in categories.Where(name => !existing.Contains(name)))
        {
            db.Add(new AssetCategory { CategoryName = category });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task SeedRegisterAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        Dictionary<string, int> categories = await db.Set<AssetCategory>()
            .ToDictionaryAsync(category => category.CategoryName, category => category.Id, cancellationToken)
            .ConfigureAwait(false);

        Dictionary<string, int> statuses = await db.Set<AssetStatus>()
            .ToDictionaryAsync(status => status.StatusName, status => status.Id, cancellationToken)
            .ConfigureAwait(false);

        // Branches are resolved through the Organization port rather than by
        // querying its tables — the same rule every other read here follows.
        int? headOffice = await locations.GetHeadOfficeIdAsync(cancellationToken).ConfigureAwait(false);

        if (headOffice is null)
        {
            return;
        }

        // Holder codes rather than ids: this module cannot query the employee
        // table, and hardcoding surrogate keys would break the moment the
        // Organization seed order changed.
        (string Number, string Name, string Category, string Status, string Serial, string? Holder)[] assets =
        [
            ("AST-1001", "Dell Latitude 5440", "Laptop", "Allocated", "DL5440-8812", "EMP-0141"),
            ("AST-1002", "HP EliteBook 840 G9", "Laptop", "Allocated", "HP840-3341", "EMP-0177"),
            ("AST-1003", "Dell UltraSharp U2723QE", "Monitor", "In Stock", "DU27-5520", null),
            ("AST-1004", "Lenovo ThinkCentre M70q", "Desktop", "In Stock", "LTC-7789", null),
            ("AST-1005", "HP LaserJet Pro M428", "Printer", "Under Repair", "HPLJ-1204", null),
            ("AST-1006", "Dell PowerEdge R650", "Server", "In Stock", "PE650-0091", null),
            ("AST-1007", "MacBook Pro 14 M3", "Laptop", "Allocated", "MBP14-6672", "EMP-0204"),
            ("AST-1008", "Cisco Catalyst 9200", "Network", "In Stock", "CC92-4410", null),
            ("AST-1009", "Lenovo ThinkPad T14s", "Laptop", "Allocated", "LT14-9034", "EMP-0223"),
            ("AST-1010", "Samsung ViewFinity S8", "Monitor", "In Stock", "SVF-2208", null),
            ("AST-1011", "HP ProBook 450 G10", "Laptop", "Scrapped", "HPB450-118", null),
            ("AST-1012", "Epson EB-X51 Projector", "Monitor", "In Stock", "EPX51-773", null),
        ];

        IReadOnlyDictionary<string, int> holders = await employees
            .GetIdsByCodeAsync([.. assets.Select(row => row.Holder).OfType<string>()], cancellationToken)
            .ConfigureAwait(false);

        foreach ((string number, string name, string category, string status, string serial, string? holder) in assets)
        {
            // An asset marked Allocated with nobody holding it is precisely the
            // contradiction this system exists to prevent, so the seed must not
            // contain one.
            int? holderId = holder is null ? null : holders.GetValueOrDefault(holder);

            db.Add(new Asset
            {
                AssetNumber = number,
                AssetName = name,
                SerialNumber = serial,
                AssetCategoryId = categories[category],
                AssetStatusId = statuses[holderId is null && status == "Allocated" ? "In Stock" : status],
                CurrentLocationId = headOffice,
                CurrentEmployeeId = holderId,
                QrCodeValue = number,
                AcquisitionDate = clock.Today.AddDays(-200),
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
