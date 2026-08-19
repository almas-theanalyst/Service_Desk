using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace AMS.Modules.ServiceLevel.Persistence.Migrations;

/// <inheritdoc />
public partial class RenameLocationToBranch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        Rename(migrationBuilder, "Location", "Branch");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        Rename(migrationBuilder, "Branch", "Location");
    }

    private static void Rename(MigrationBuilder migrationBuilder, string from, string to)
    {
        var schema = "ServiceLevel";
        var fromPlural = from == "Branch" ? "Branches" : "Locations";
        var toPlural = to == "Branch" ? "Branches" : "Locations";
        var tables = new[]
        {
            $"Holiday{from}",
            $"{from}OperationalDay",
            $"{from}OperationalHour",
            $"{from}OperationalHourHistory",
            $"{from}SaturdayRule",
        };

        migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[HolidayCalendar].[AppliesToAll{fromPlural}]', N'AppliesToAll{toPlural}', N'COLUMN';");

        foreach (var table in tables)
        {
            migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[{table}]', N'{table.Replace(from, to)}', N'OBJECT';");
        }

        migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[Holiday{to}].[{from}Id]', N'{to}Id', N'COLUMN';");
        migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[{to}OperationalHour].[{from}Id]', N'{to}Id', N'COLUMN';");
        migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[{to}OperationalDay].[{from}OperationalHourId]', N'{to}OperationalHourId', N'COLUMN';");
        migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[{to}SaturdayRule].[{from}OperationalHourId]', N'{to}OperationalHourId', N'COLUMN';");

        RenameIndex(migrationBuilder, $"Holiday{to}", $"IX_Holiday{from}_{from}Id", $"IX_Holiday{to}_{to}Id");
        RenameIndex(migrationBuilder, $"{to}OperationalDay", $"UX_{from}OperationalDay_Day", $"UX_{to}OperationalDay_Day");
        RenameIndex(migrationBuilder, $"{to}OperationalHour", $"UX_{from}OperationalHour_{from}", $"UX_{to}OperationalHour_{to}");
        RenameIndex(migrationBuilder, $"{to}OperationalHourHistory", $"ix_{from}OperationalHourHistory", $"ix_{to}OperationalHourHistory");
        RenameIndex(migrationBuilder, $"{to}SaturdayRule", $"UX_{from}SaturdayRule_Occurrence", $"UX_{to}SaturdayRule_Occurrence");

        var constraints = new[]
        {
            ($"Holiday{to}", $"PK_Holiday{from}", $"PK_Holiday{to}"),
            ($"Holiday{to}", $"FK_Holiday{from}_HolidayCalendar_HolidayCalendarId", $"FK_Holiday{to}_HolidayCalendar_HolidayCalendarId"),
            ($"{to}OperationalDay", $"PK_{from}OperationalDay", $"PK_{to}OperationalDay"),
            ($"{to}OperationalDay", $"FK_{from}OperationalDay_{from}OperationalHour_{from}OperationalHourId", $"FK_{to}OperationalDay_{to}OperationalHour_{to}OperationalHourId"),
            ($"{to}OperationalDay", $"CK_{from}OperationalDay_CustomBreak", $"CK_{to}OperationalDay_CustomBreak"),
            ($"{to}OperationalDay", $"CK_{from}OperationalDay_CustomTimes", $"CK_{to}OperationalDay_CustomTimes"),
            ($"{to}OperationalDay", $"CK_{from}OperationalDay_DayOfWeek", $"CK_{to}OperationalDay_DayOfWeek"),
            ($"{to}OperationalDay", $"CK_{from}OperationalDay_DayType", $"CK_{to}OperationalDay_DayType"),
            ($"{to}OperationalHour", $"PK_{from}OperationalHour", $"PK_{to}OperationalHour"),
            ($"{to}OperationalHour", $"CK_{from}OperationalHour_BreakInside", $"CK_{to}OperationalHour_BreakInside"),
            ($"{to}OperationalHour", $"CK_{from}OperationalHour_BreakPair", $"CK_{to}OperationalHour_BreakPair"),
            ($"{to}OperationalHour", $"CK_{from}OperationalHour_DeferMinutes", $"CK_{to}OperationalHour_DeferMinutes"),
            ($"{to}OperationalHour", $"CK_{from}OperationalHour_Window", $"CK_{to}OperationalHour_Window"),
            ($"{to}OperationalHour", $"DF_{from}OperationalHour_ConcurrencyStamp", $"DF_{to}OperationalHour_ConcurrencyStamp"),
            ($"{to}OperationalHour", $"DF_{from}OperationalHour_DeferFinalMinutes", $"DF_{to}OperationalHour_DeferFinalMinutes"),
            ($"{to}OperationalHour", $"DF_{from}OperationalHour_DeferOnFriday", $"DF_{to}OperationalHour_DeferOnFriday"),
            ($"{to}OperationalHour", $"DF_{from}OperationalHour_IsRoundTheClock", $"DF_{to}OperationalHour_IsRoundTheClock"),
            ($"{to}SaturdayRule", $"PK_{from}SaturdayRule", $"PK_{to}SaturdayRule"),
            ($"{to}SaturdayRule", $"FK_{from}SaturdayRule_{from}OperationalHour_{from}OperationalHourId", $"FK_{to}SaturdayRule_{to}OperationalHour_{to}OperationalHourId"),
            ($"{to}SaturdayRule", $"CK_{from}SaturdayRule_Occurrence", $"CK_{to}SaturdayRule_Occurrence"),
        };

        foreach (var (_, oldName, newName) in constraints)
        {
            migrationBuilder.Sql($"EXEC sp_rename N'[{schema}].[{oldName}]', N'{newName}', N'OBJECT';");
        }
    }

    private static void RenameIndex(MigrationBuilder migrationBuilder, string table, string oldName, string newName)
    {
        migrationBuilder.Sql($"EXEC sp_rename N'[ServiceLevel].[{table}].[{oldName}]', N'{newName}', N'INDEX';");
    }
}
