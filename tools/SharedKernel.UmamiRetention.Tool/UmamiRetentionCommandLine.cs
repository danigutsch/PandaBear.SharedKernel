using System.CommandLine;
using System.Globalization;
using Npgsql;
using SharedKernel.IO;
using SharedKernel.InputNormalization;
using SharedKernel.Processes;

namespace SharedKernel.UmamiRetention.Tool;

/// <summary>Builds the <c>umami-retention</c> command tree.</summary>
internal static class UmamiRetentionCommandLine
{
    /// <summary>The environment variable that holds the connection string when no file is given.</summary>
    public const string ConnectionStringVariable = "UMAMI_RETENTION_CONNECTION_STRING";

    /// <summary>Creates the command tree.</summary>
    /// <param name="readEnvironment">Reads an environment variable; returns <see langword="null"/> when it is not set.</param>
    /// <param name="timeProvider">The clock that the period is measured from.</param>
    public static RootCommand Create(Func<string, string?> readEnvironment, TimeProvider timeProvider)
    {
        var rowMonths = new Option<int>("--row-months")
        {
            Description = "Months that visit rows stay in the database. The privacy notice names the same period.",
            HelpName = "months",
            Required = true,
        };
        var minimumVisitors = new Option<int>("--minimum-visitors")
        {
            Description = "Least number of different visitors that a daily total may describe.",
            HelpName = "count",
            DefaultValueFactory = static _ => UmamiRetentionOptions.DefaultMinimumVisitors,
        };
        var batchRows = new Option<int>("--batch-rows")
        {
            Description = "Rows after which a transaction takes no further page or row.",
            HelpName = "count",
            DefaultValueFactory = static _ => UmamiRetentionOptions.DefaultBatchRows,
        };
        var connectionFile = new Option<string>("--connection-file")
        {
            Description = $"File that holds the Npgsql connection string. Without it the command reads {ConnectionStringVariable}.",
            HelpName = "file",
        };
        RequireAtLeast(rowMonths, 1);
        RequireAtLeast(minimumVisitors, 2);
        RequireAtLeast(batchRows, 1);

        var run = new Command("run", "Turn rows older than the period into anonymous daily totals, delete them and exit.")
        {
            rowMonths,
            minimumVisitors,
            batchRows,
            connectionFile,
        };
        run.SetAction(async (parseResult, ct) =>
        {
            var options = new UmamiRetentionOptions
            {
                RowMonths = parseResult.GetRequiredValue(rowMonths),
                MinimumVisitors = parseResult.GetRequiredValue(minimumVisitors),
                BatchRows = parseResult.GetRequiredValue(batchRows),
            };
            var configuration = parseResult.InvocationConfiguration;
            try
            {
                var connectionString = await ReadConnectionString(parseResult.GetValue(connectionFile), readEnvironment, ct).ConfigureAwait(false);
                using var dataSource = CreateDataSource(connectionString);
                var report = await new UmamiRetentionJob(dataSource, options, timeProvider).Run(ct).ConfigureAwait(false);
                await configuration.Output.WriteLineAsync(Summary(report).AsMemory(), ct).ConfigureAwait(false);
                return ToolExitCodes.Success;
            }
            catch (Exception exception) when (exception is UmamiRetentionException or NpgsqlException or IOException or UnauthorizedAccessException)
            {
                await configuration.Error.WriteLineAsync(ControlCharacters.Escape(Describe(exception)).AsMemory(), CancellationToken.None).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }
        });

        var root = new RootCommand("Enforces a storage period on the PostgreSQL database of a self-hosted Umami.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(run);
        return root;
    }

    private static void RequireAtLeast(Option<int> option, int minimum) =>
        option.Validators.Add(result =>
        {
            if (result.Tokens.Count > 0 && result.GetValueOrDefault<int>() < minimum)
            {
                result.AddError(string.Create(CultureInfo.InvariantCulture, $"{option.Name} must be at least {minimum}."));
            }
        });

    private static async Task<string> ReadConnectionString(string? file, Func<string, string?> readEnvironment, CancellationToken ct)
    {
        var value = file is null
            ? readEnvironment(ConnectionStringVariable)
            : await BoundedReader.ReadAllText(file, BoundedReader.TextFileLimit, ct).ConfigureAwait(false);
        return string.IsNullOrWhiteSpace(value)
            ? throw new UmamiRetentionException($"No connection string: set {ConnectionStringVariable} or name a file that holds it with --connection-file.")
            : value.Trim();
    }

    private static NpgsqlDataSource CreateDataSource(string connectionString)
    {
        try
        {
            // WHY: A first run on a large database can need more than the default 30 seconds for one statement.
            return NpgsqlDataSource.Create(new NpgsqlConnectionStringBuilder(connectionString) { CommandTimeout = 0 });
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            // WHY: The parser's message can repeat a part of the connection string, such as a password with an unquoted semicolon.
            throw new UmamiRetentionException("The connection string is not an Npgsql connection string, such as Host=...;Database=...;Username=...;Password=....");
        }
    }

    private static string Describe(Exception exception) =>
        exception is PostgresException postgres
            ? $"The database refused a statement: {postgres.SqlState} {postgres.MessageText}"
            : exception.Message;

    private static string Summary(UmamiRetentionReport report) => string.Create(
        CultureInfo.InvariantCulture,
        $"cutoff={report.Cutoff:yyyy-MM-dd} rows_aggregated={report.RowsAggregated} rows_deleted={report.RowsDeleted} combinations_suppressed={report.CombinationsSuppressed} undated_rows_deleted={report.UndatedRowsDeleted}");
}
