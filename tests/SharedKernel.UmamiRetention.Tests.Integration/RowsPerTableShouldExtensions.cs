namespace SharedKernel.UmamiRetention.Tests.Integration;

/// <summary>Assertions on the row counts of Umami's visit tables.</summary>
internal static class RowsPerTableShouldExtensions
{
    /// <summary>Checks that every visit table holds <paramref name="expected"/> rows, naming the tables that do not.</summary>
    public static void ShouldAllHave(this Dictionary<string, long> rows, long expected, string userMessage) =>
        rows.Where(table => table.Value != expected).Select(static table => $"{table.Key}: {table.Value}").ShouldBeEmpty(userMessage);
}
