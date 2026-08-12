using Microsoft.EntityFrameworkCore;

namespace AMS.PersistenceGates.Tests;

/// <summary>One row of the stand-in temporal table.</summary>
public sealed class GateAsset
{
    public int Id { get; set; }

    public string Name { get; set; } = string.Empty;
}

/// <summary>
/// Maps <see cref="GateAsset"/> exactly as docs/03 Â§4 prescribes for the five
/// system-versioned tables: no RowVersion, period start as the concurrency
/// token.
/// </summary>
public sealed class GateAssetsContext(DbContextOptions<GateAssetsContext> options) : DbContext(options)
{
    public DbSet<GateAsset> Assets => Set<GateAsset>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var entity = modelBuilder.Entity<GateAsset>();

        entity.ToTable("GateAsset", "Assets", table => table.IsTemporal(temporal =>
        {
            temporal.HasPeriodStart("SysStartTime");
            temporal.HasPeriodEnd("SysEndTime");
            temporal.UseHistoryTable("GateAssetHistory", "Assets");
        }));

        entity.Property(x => x.Name).HasMaxLength(100).IsRequired();

        // The line under test. R2-1 removed RowVersion from these tables
        // because SQL Server forbids it, and nominated SysStartTime instead.
        entity.Property<DateTime>("SysStartTime")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();
    }
}

/// <summary>
/// GATE A â€” docs/03DATABASEEFCORESTANDARDS.md Â§4.
/// </summary>
/// <remarks>
/// Four questions, asked before eighty-seven entity configurations depend on
/// the answer. Test 4 is the one expected to be difficult: SQL Server stamps
/// SysStartTime from the TRANSACTION start time, so two updates inside one
/// transaction produce the same value.
/// </remarks>
[Collection(nameof(SqlServerCollectionDefinition))]
public sealed class GateATemporalConcurrency(SqlServerFixture fixture)
{
    [Fact]
    public async Task Test1_stale_token_is_rejected()
    {
        var id = await SeedAsync("Laptop");

        await using var first = NewContext();
        await using var second = NewContext();

        var a = await first.Assets.SingleAsync(x => x.Id == id);
        var b = await second.Assets.SingleAsync(x => x.Id == id);

        a.Name = "Laptop (first writer)";
        await first.SaveChangesAsync();

        b.Name = "Laptop (second writer)";

        // b still holds the SysStartTime it loaded, which the first write replaced.
        await Should.ThrowAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());
    }

    [Fact]
    public async Task Test2_fresh_token_succeeds()
    {
        var id = await SeedAsync("Monitor");

        await using var context = NewContext();
        var asset = await context.Assets.SingleAsync(x => x.Id == id);

        asset.Name = "Monitor (renamed)";
        var affected = await context.SaveChangesAsync();

        affected.ShouldBe(1);
    }

    [Fact]
    public async Task Test3_token_is_refreshed_after_save()
    {
        // The one that decides whether a second save in the same request works.
        // If EF does not read the new period value back, the tracked entity
        // keeps the old one and the next save throws a false 412.
        var id = await SeedAsync("Printer");

        await using var context = NewContext();
        var asset = await context.Assets.SingleAsync(x => x.Id == id);

        var loaded = context.Entry(asset).Property<DateTime>("SysStartTime").CurrentValue;

        asset.Name = "Printer (renamed)";
        await context.SaveChangesAsync();

        var afterSave = context.Entry(asset).Property<DateTime>("SysStartTime").CurrentValue;
        var inDatabase = await fixture.ScalarAsync<DateTime>(
            $"SELECT [SysStartTime] FROM [Assets].[GateAsset] WHERE [Id] = {id};");

        afterSave.ShouldNotBe(loaded, "the period start must move when the row is updated");
        afterSave.ShouldBe(inDatabase, "the tracked token must match what SQL Server stored");
    }

    [Fact]
    public async Task Test4_two_updates_in_one_transaction_both_succeed()
    {
        var id = await SeedAsync("Scanner");

        await using var context = NewContext();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var asset = await context.Assets.SingleAsync(x => x.Id == id);

        asset.Name = "Scanner (first edit)";
        await context.SaveChangesAsync();

        asset.Name = "Scanner (second edit)";
        await context.SaveChangesAsync();

        await transaction.CommitAsync();

        var finalName = await fixture.ScalarAsync<string>(
            $"SELECT [Name] FROM [Assets].[GateAsset] WHERE [Id] = {id};");

        finalName.ShouldBe("Scanner (second edit)");
    }

    private GateAssetsContext NewContext() =>
        new(new DbContextOptionsBuilder<GateAssetsContext>()
            .UseSqlServer(fixture.ConnectionString)
            .Options);

    private async Task<int> SeedAsync(string name)
    {
        await using var context = NewContext();
        var asset = new GateAsset { Name = name };
        context.Assets.Add(asset);
        await context.SaveChangesAsync();
        return asset.Id;
    }
}
