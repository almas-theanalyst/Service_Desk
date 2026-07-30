using AMS.Api.Common.Auth;
using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;
using AMS.Api.Modules.Assets.Domain;
using AMS.Api.Modules.Identity.Domain;
using AMS.Api.Modules.Organization.Domain;
using AMS.Api.Modules.ServiceDesk.Domain;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace AMS.Api.Common.Development;

/// <summary>
/// Fills an empty development database with enough data to drive every screen.
/// </summary>
/// <remarks>
/// Two distinct jobs, deliberately separated:
/// <para>
/// The <b>reference data</b> — capabilities, the four shipped roles, asset
/// statuses, request statuses — is not sample data. Endpoints fail without it
/// (a capability missing from the registry denies everyone; a missing "In Stock"
/// status makes every return throw). It is seeded in every environment.
/// </para>
/// <para>
/// The <b>sample data</b> — branches, people, twelve assets, tickets — exists so
/// the app demonstrates itself, and is seeded only in Development.
/// </para>
/// Both are idempotent and additive: the seeder checks before inserting and
/// never updates or deletes. Running it against a database someone has been
/// working in must not undo their afternoon.
/// </remarks>
internal static class DevelopmentSeeder
{
    public static async Task SeedAsync(WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();

        AmsDbContext db = scope.ServiceProvider.GetRequiredService<AmsDbContext>();
        AmsOptions options = scope.ServiceProvider.GetRequiredService<IOptions<AmsOptions>>().Value;
        IPasswordHasher<object> hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<object>>();
        IClock clock = scope.ServiceProvider.GetRequiredService<IClock>();

        await SeedReferenceDataAsync(db, CancellationToken.None).ConfigureAwait(false);

        if (options.SeedDevelopmentData && app.Environment.IsDevelopment())
        {
            await SeedSampleDataAsync(db, hasher, clock, CancellationToken.None).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Capabilities, roles and the status lookups. Required for the API to
    /// function at all, so this runs everywhere.
    /// </summary>
    private static async Task SeedReferenceDataAsync(AmsDbContext db, CancellationToken cancellationToken)
    {
        // The capability registry is derived from the constants the endpoints
        // actually use, so it cannot drift from them. A capability referenced by
        // an endpoint but absent here would deny everyone, silently, forever.
        HashSet<string> knownCapabilities = [.. await db.Set<Capability>()
            .Select(capability => capability.Name)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false)];

        foreach (string name in Capabilities.All.Where(name => !knownCapabilities.Contains(name)))
        {
            db.Add(new Capability
            {
                Name = name,
                Module = name.Split('.', 2)[0],
                Description = null,
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        foreach (string roleName in WellKnownRoles.All)
        {
            bool exists = await db.Set<Role>()
                .AnyAsync(role => role.RoleName == roleName, cancellationToken)
                .ConfigureAwait(false);

            if (exists)
            {
                // Never re-grant. An administrator who removed a capability from
                // BranchAdmin should not find it restored on the next restart.
                continue;
            }

            Role role = new()
            {
                RoleName = roleName,
                IsSystemRole = true,
                IsActive = true,
            };

            db.Add(role);
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            foreach (string capability in WellKnownRoles.DefaultCapabilitiesFor(roleName))
            {
                db.Add(new RoleCapability { RoleId = role.Id, CapabilityName = capability });
            }
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await SeedLookupAsync(
            db,
            db.Set<AssetStatus>(),
            status => status.StatusName,
            [
                new AssetStatus { StatusName = "In Stock", DisplayOrder = 1 },
                new AssetStatus { StatusName = "Allocated", DisplayOrder = 2 },
                new AssetStatus { StatusName = "In Transit", DisplayOrder = 3 },
                new AssetStatus { StatusName = "Under Repair", DisplayOrder = 4 },
                new AssetStatus { StatusName = "Missing", DisplayOrder = 5 },
                new AssetStatus { StatusName = "Scrapped", IsTerminal = true, DisplayOrder = 6 },
                new AssetStatus { StatusName = "Disposed", IsTerminal = true, DisplayOrder = 7 },
            ],
            cancellationToken).ConfigureAwait(false);

        await SeedLookupAsync(
            db,
            db.Set<RequestStatus>(),
            status => status.StatusName,
            [
                new RequestStatus { StatusName = "Open", DisplayOrder = 1 },
                new RequestStatus { StatusName = "Assigned", DisplayOrder = 2 },
                new RequestStatus { StatusName = "InProgress", DisplayOrder = 3 },
                new RequestStatus { StatusName = "OnHold", DisplayOrder = 4 },
                new RequestStatus { StatusName = "Resolved", DisplayOrder = 5 },
                new RequestStatus { StatusName = "Closed", IsClosedState = true, DisplayOrder = 6 },
                new RequestStatus { StatusName = "Rejected", IsClosedState = true, DisplayOrder = 7 },
            ],
            cancellationToken).ConfigureAwait(false);

        await SeedLookupAsync(
            db,
            db.Set<AssetCategory>(),
            category => category.CategoryName,
            [
                new AssetCategory { CategoryName = "Laptop" },
                new AssetCategory { CategoryName = "Desktop" },
                new AssetCategory { CategoryName = "Monitor" },
                new AssetCategory { CategoryName = "Printer" },
                new AssetCategory { CategoryName = "Server" },
                new AssetCategory { CategoryName = "Network" },
            ],
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Inserts only the rows whose natural key is not already present.</summary>
    private static async Task SeedLookupAsync<TEntity>(
        AmsDbContext db,
        DbSet<TEntity> set,
        Func<TEntity, string> keySelector,
        IReadOnlyCollection<TEntity> candidates,
        CancellationToken cancellationToken)
        where TEntity : class
    {
        List<TEntity> existing = await set.ToListAsync(cancellationToken).ConfigureAwait(false);
        HashSet<string> keys = [.. existing.Select(keySelector)];

        foreach (TEntity candidate in candidates.Where(candidate => !keys.Contains(keySelector(candidate))))
        {
            db.Add(candidate);
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Branches, people, assets and a signed-in-able administrator. Development
    /// only — the password below is deliberately obvious, and it must never be a
    /// password that works anywhere real.
    /// </summary>
    private static async Task SeedSampleDataAsync(
        AmsDbContext db,
        IPasswordHasher<object> hasher,
        IClock clock,
        CancellationToken cancellationToken)
    {
        if (await db.Set<Location>().AnyAsync(cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        Location head = new() { LocationCode = "HO", LocationName = "Head Office", IsHeadOffice = true };
        Location chennai = new() { LocationCode = "CHN", LocationName = "Chennai Branch" };
        Location pune = new() { LocationCode = "PNQ", LocationName = "Pune Branch" };
        Location delhi = new() { LocationCode = "DEL", LocationName = "Delhi Branch" };
        db.AddRange(head, chennai, pune, delhi);

        Department it = new() { DepartmentName = "Information Technology" };
        Department finance = new() { DepartmentName = "Finance" };
        Department hr = new() { DepartmentName = "Human Resources" };
        Department operations = new() { DepartmentName = "Operations" };
        Department admin = new() { DepartmentName = "Admin", IsActive = false };
        db.AddRange(it, finance, hr, operations, admin);

        db.AddRange(
            new Vendor { VendorName = "Dell India", ContactPerson = "Ravi Menon", Phone = "+91 98400 11223" },
            new Vendor { VendorName = "HP Enterprise", ContactPerson = "Sunita Rao", Phone = "+91 98111 44556" },
            new Vendor { VendorName = "Redington", ContactPerson = "Imran Khan", Phone = "+91 99620 77889" },
            new Vendor { VendorName = "Microsoft", ContactPerson = "Partner Desk", Phone = "1800 111 100" });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        Employee arun = new() { EmployeeCode = "EMP-0141", FullName = "Arun Prakash", DepartmentId = it.Id, LocationId = head.Id };
        Employee meera = new() { EmployeeCode = "EMP-0177", FullName = "Meera Iyer", DepartmentId = finance.Id, LocationId = chennai.Id };
        Employee sanjay = new() { EmployeeCode = "EMP-0189", FullName = "Sanjay Kulkarni", DepartmentId = operations.Id, LocationId = chennai.Id };
        Employee divya = new() { EmployeeCode = "EMP-0204", FullName = "Divya Nair", DepartmentId = it.Id, LocationId = delhi.Id };
        Employee rahul = new() { EmployeeCode = "EMP-0218", FullName = "Rahul Verma", DepartmentId = admin.Id, LocationId = pune.Id };
        Employee kavitha = new() { EmployeeCode = "EMP-0223", FullName = "Kavitha Raman", DepartmentId = finance.Id, LocationId = head.Id };
        db.AddRange(arun, meera, sanjay, divya, rahul, kavitha);

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        Dictionary<string, int> categories = await db.Set<AssetCategory>()
            .ToDictionaryAsync(category => category.CategoryName, category => category.Id, cancellationToken)
            .ConfigureAwait(false);

        Dictionary<string, int> statuses = await db.Set<AssetStatus>()
            .ToDictionaryAsync(status => status.StatusName, status => status.Id, cancellationToken)
            .ConfigureAwait(false);

        (string Number, string Name, string Category, string Status, string Serial, int Location, int? Holder)[] assets =
        [
            ("AST-1001", "Dell Latitude 5440", "Laptop", "Allocated", "DL5440-8812", head.Id, arun.Id),
            ("AST-1002", "HP EliteBook 840 G9", "Laptop", "Allocated", "HP840-3341", chennai.Id, meera.Id),
            ("AST-1003", "Dell UltraSharp U2723QE", "Monitor", "In Stock", "DU27-5520", head.Id, null),
            ("AST-1004", "Lenovo ThinkCentre M70q", "Desktop", "In Stock", "LTC-7789", pune.Id, null),
            ("AST-1005", "HP LaserJet Pro M428", "Printer", "Under Repair", "HPLJ-1204", chennai.Id, null),
            ("AST-1006", "Dell PowerEdge R650", "Server", "In Stock", "PE650-0091", head.Id, null),
            ("AST-1007", "MacBook Pro 14 M3", "Laptop", "Allocated", "MBP14-6672", delhi.Id, divya.Id),
            ("AST-1008", "Cisco Catalyst 9200", "Network", "In Stock", "CC92-4410", head.Id, null),
            ("AST-1009", "Lenovo ThinkPad T14s", "Laptop", "Allocated", "LT14-9034", head.Id, kavitha.Id),
            ("AST-1010", "Samsung ViewFinity S8", "Monitor", "In Stock", "SVF-2208", delhi.Id, null),
            ("AST-1011", "HP ProBook 450 G10", "Laptop", "Scrapped", "HPB450-118", head.Id, null),
            ("AST-1012", "Epson EB-X51 Projector", "Monitor", "In Stock", "EPX51-773", pune.Id, null),
        ];

        foreach ((string number, string name, string category, string status, string serial, int location, int? holder) in assets)
        {
            db.Add(new Asset
            {
                AssetNumber = number,
                AssetName = name,
                SerialNumber = serial,
                AssetCategoryId = categories[category],
                AssetStatusId = statuses[status],
                CurrentLocationId = location,
                CurrentEmployeeId = holder,
                QrCodeValue = number,
                AcquisitionDate = clock.Today.AddDays(-200),
            });
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await SeedAdministratorAsync(db, hasher, arun.Id, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Creates the one account a developer can actually sign in with.</summary>
    private static async Task SeedAdministratorAsync(
        AmsDbContext db,
        IPasswordHasher<object> hasher,
        int employeeId,
        CancellationToken cancellationToken)
    {
        if (await db.Set<User>().AnyAsync(user => user.Username == "admin", cancellationToken).ConfigureAwait(false))
        {
            return;
        }

        User admin = new()
        {
            Username = "admin",
            DisplayName = "Development Administrator",
            EmployeeId = employeeId,
            // Scoped to every branch rather than listed against four, so the
            // development account behaves like the regional admin the branch
            // scoping was designed for.
            HasAllBranches = true,
            IsActive = true,
        };

        // Deliberately obvious. This seeder only ever runs in Development, and a
        // plausible-looking password here is one somebody eventually reuses.
        admin.PasswordHash = hasher.HashPassword(admin, "development-only");

        db.Add(admin);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        int superAdminRoleId = await db.Set<Role>()
            .Where(role => role.RoleName == WellKnownRoles.SuperAdmin)
            .Select(role => role.Id)
            .FirstAsync(cancellationToken)
            .ConfigureAwait(false);

        db.Add(new UserRole { UserId = admin.Id, RoleId = superAdminRoleId });

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
