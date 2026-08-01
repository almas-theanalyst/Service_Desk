using System.Globalization;

using AMS.Api.Common.Configuration;
using AMS.Api.Common.Persistence;
using AMS.Api.Common.Time;

using FarImporter.Far;
using FarImporter.Import;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace FarImporter;

/// <summary>
/// Loads a Fujitec Fixed Asset Register export into the AMS database.
/// </summary>
/// <remarks>
/// A tool rather than a startup seeder, for three reasons. The file is three
/// megabytes of real financial data and parsing it on every application start
/// would be paid by every start. An import over seven thousand rows needs a dry
/// run and a rejection report before anybody commits it, and a seeder has
/// nowhere to put either. And a seeder runs unattended, which is the wrong shape
/// for a job whose failure mode is a wrong asset register that looks right.
/// <para>
/// Usage:
///   FarImporter --file "Fujitec India- FAR as on 18-07-2026.xlsx" --dry-run
///   FarImporter --file &lt;path&gt; --connection "Server=...;Database=AssetManagement;..."
///                --report rejections.csv
/// </para>
/// </remarks>
internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        try
        {
            var arguments = Arguments.Parse(args);

            if (arguments.ShowHelp)
            {
                await Console.Out.WriteLineAsync(Arguments.Usage).ConfigureAwait(false);
                return 0;
            }

            return await RunAsync(arguments).ConfigureAwait(false);
        }
        catch (Exception error) when (error is InvalidDataException or InvalidOperationException or ArgumentException)
        {
            // The failures a person can do something about, reported as a sentence
            // rather than a stack trace. Anything else keeps its stack, because a
            // surprise during a financial import should look like one.
            await Console.Error.WriteLineAsync($"Import failed: {error.Message}").ConfigureAwait(false);
            return 1;
        }
    }

    private static async Task<int> RunAsync(Arguments arguments)
    {
        if (!File.Exists(arguments.File))
        {
            await Console.Error.WriteLineAsync($"No such file: {arguments.File}").ConfigureAwait(false);
            return 1;
        }

        await Console.Out.WriteLineAsync($"Reading {Path.GetFileName(arguments.File)} …").ConfigureAwait(false);

        var reader = new FarWorkbookReader();

        IReadOnlyList<FarRow> rows;

        await using (FileStream stream = File.OpenRead(arguments.File))
        {
            rows = reader.Read(stream);
        }

        await Console.Out
            .WriteLineAsync(rows.Count.ToString(CultureInfo.InvariantCulture) + " register rows.")
            .ConfigureAwait(false);

        DbContextOptions<AmsDbContext> options = new DbContextOptionsBuilder<AmsDbContext>()
            .UseSqlServer(arguments.ConnectionString)
            .Options;

        await using var db = new AmsDbContext(options);

        var clock = new SystemClock(Options.Create(new AmsOptions()));

        var runner = new FarImportRunner(db, clock);

        // One transaction for the whole file. A register half-loaded is worse than
        // one not loaded: the counts reconcile against nothing, and the only way to
        // find out which half landed is to compare seven thousand rows by hand.
        await using IDbContextTransaction transaction =
            await db.Database.BeginTransactionAsync().ConfigureAwait(false);

        ImportSummary summary = await runner.RunAsync(rows, arguments.DryRun, CancellationToken.None)
            .ConfigureAwait(false);

        if (arguments.DryRun)
        {
            await transaction.RollbackAsync().ConfigureAwait(false);
        }
        else
        {
            await transaction.CommitAsync().ConfigureAwait(false);
        }

        await Console.Out.WriteLineAsync().ConfigureAwait(false);
        await Console.Out.WriteLineAsync(summary.Describe(arguments.DryRun)).ConfigureAwait(false);

        if (arguments.ReportPath is not null)
        {
            await File.WriteAllTextAsync(arguments.ReportPath, summary.ToCsv()).ConfigureAwait(false);

            await Console.Out
                .WriteLineAsync($"Rejections and warnings written to {arguments.ReportPath}")
                .ConfigureAwait(false);
        }
        else if (summary.Rejections.Count > 0)
        {
            await Console.Out.WriteLineAsync("First rejections:").ConfigureAwait(false);

            foreach (FarRejection rejection in summary.Rejections.Take(10))
            {
                await Console.Out
                    .WriteLineAsync($"  row {rejection.RowNumber}: {rejection.AssetNumber} — {rejection.Reason}")
                    .ConfigureAwait(false);
            }

            await Console.Out.WriteLineAsync("Pass --report <path> for the full list.").ConfigureAwait(false);
        }

        // Rejections are a non-zero exit even though the rest imported: a scheduled
        // run that drops rows and reports success is how a register quietly stops
        // matching the spreadsheet it came from.
        return summary.Succeeded ? 0 : 2;
    }

    private sealed record Arguments
    {
        public const string Usage = """
            FarImporter — loads a Fixed Asset Register export into AMS.

              --file <path>          The .xlsx export. Required.
              --connection <string>  SQL Server connection string. Falls back to
                                     ConnectionStrings:AssetManagement in appsettings.json.
              --dry-run              Read, map and count, then roll back.
              --report <path>        Write rejections and warnings to a CSV.
              --help                 This text.
            """;

        public required string File { get; init; }

        public required string ConnectionString { get; init; }

        public bool DryRun { get; init; }

        public string? ReportPath { get; init; }

        public bool ShowHelp { get; init; }

        public static Arguments Parse(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);

            if (args.Contains("--help") || args.Length == 0)
            {
                return new Arguments { File = string.Empty, ConnectionString = string.Empty, ShowHelp = true };
            }

            string? file = Value(args, "--file");
            string? connection = Value(args, "--connection");
            string? report = Value(args, "--report");

            if (string.IsNullOrWhiteSpace(file))
            {
                throw new ArgumentException("--file is required. Run with --help for usage.");
            }

            // Environment variables are banned as a configuration source
            // (BannedSymbols.txt) so that every setting is one a reader can find.
            connection ??= new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true)
                .Build()
                .GetConnectionString("AssetManagement");

            if (string.IsNullOrWhiteSpace(connection))
            {
                throw new ArgumentException(
                    "No connection string. Pass --connection or set ConnectionStrings:AssetManagement " +
                    "in appsettings.json beside the executable.");
            }

            return new Arguments
            {
                File = file,
                ConnectionString = connection,
                DryRun = args.Contains("--dry-run"),
                ReportPath = report,
            };
        }

        private static string? Value(string[] args, string name)
        {
            int index = Array.IndexOf(args, name);

            return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
        }
    }
}
