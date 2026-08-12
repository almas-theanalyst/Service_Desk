using AMS.Modules.ServiceDesk.Persistence;
using AMS.SharedKernel.Abstractions;
using AMS.SharedKernel.Persistence;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace AMS.Modules.ServiceDesk.Tests;

/// <summary>A clock the tests own.</summary>
public sealed class TestClock : IClock
{
    public DateTime UtcNow { get; set; } = new(2026, 8, 12, 9, 0, 0, DateTimeKind.Utc);

    public void Advance(TimeSpan by) => UtcNow = UtcNow.Add(by);
}

/// <summary>A caller the tests own.</summary>
public sealed class TestCurrentUser : ICurrentUser
{
    public int Id { get; set; } = 1;

    public string Username { get; set; } = "test-admin";

    public int? EmployeeId { get; set; }

    public bool HasAllBranches { get; set; } = true;

    public IReadOnlySet<int> BranchIds { get; set; } = new HashSet<int>();

    public IReadOnlySet<string> Capabilities { get; set; } = new HashSet<string>();
}

/// <summary>The ServiceDesk schema, built by the module's own migrations.</summary>
public sealed class ServiceDeskFixture : IAsyncLifetime
{
    private const string Instance = @".\SQLEXPRESS2022";
    private const string Database = "AMS_ServiceDeskTests";

    public string ConnectionString { get; } =
        $"Server={Instance};Database={Database};Integrated Security=true;"
        + "TrustServerCertificate=true;MultipleActiveResultSets=true";

    public TestClock Clock { get; } = new();

    public TestCurrentUser CurrentUser { get; } = new();

    /// <summary>The same registrations the module makes.</summary>
    public SqlErrorTranslator SqlErrors { get; } = new SqlErrorTranslator()
        .Register("UX_RequestStatus_Name", "RequestStatus.NameTaken",
            "A ticket status with that name already exists.")
        .Register("UX_RequestCategory_Name", "RequestCategory.NameTaken",
            "A category with that name already exists.")
        .Register("UX_RequestSubCategory_Name", "RequestSubCategory.NameTaken",
            "That category already has a sub-category with this name.")
        .Register("UX_SupportTeam_Name", "SupportTeam.NameTaken",
            "A team with that name already exists.")
        .Register("UX_SupportTeam_OneDefault", "SupportTeam.DefaultExists",
            "Another team is already the default. Clear that one first.")
        .Register("UX_ServiceTemplate_Name", "ServiceTemplate.NameTaken",
            "A template with that name already exists.")
        .Register("UX_ServiceRequest_Number", "ServiceRequest.NumberTaken",
            "That ticket number is already in use.");

    public async ValueTask InitializeAsync()
    {
        await DropDatabaseAsync();
        await ExecuteOnMasterAsync($"CREATE DATABASE [{Database}];");

        await using var context = NewContext();
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await DropDatabaseAsync();

    public ServiceDeskDbContext NewContext() =>
        new(new DbContextOptionsBuilder<ServiceDeskDbContext>()
            .UseSqlServer(ConnectionString, sql => sql.MigrationsHistoryTable(
                "__EFMigrationsHistory", ServiceDeskDbContext.SchemaName))
            .Options);

    public async Task ResetAsync() => await ExecuteAsync("""
        DELETE FROM [ServiceDesk].[ServiceTemplate];
        DELETE FROM [ServiceDesk].[SupportTeamMember];
        DELETE FROM [ServiceDesk].[SupportTeam];
        DELETE FROM [ServiceDesk].[RequestSubCategory];
        DELETE FROM [ServiceDesk].[RequestCategory];
        """);

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task DropDatabaseAsync() => await ExecuteOnMasterAsync($"""
        IF DB_ID('{Database}') IS NOT NULL
        BEGIN
            ALTER DATABASE [{Database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE;
            DROP DATABASE [{Database}];
        END
        """);

    private static async Task ExecuteOnMasterAsync(string sql)
    {
        await using var connection = new SqlConnection(
            $"Server={Instance};Database=master;Integrated Security=true;TrustServerCertificate=true");
        await connection.OpenAsync();
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }
}

[CollectionDefinition(nameof(ServiceDeskCollectionDefinition))]
public sealed class ServiceDeskCollectionDefinition : ICollectionFixture<ServiceDeskFixture>;
