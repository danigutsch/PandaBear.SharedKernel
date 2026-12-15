namespace SharedKernel.Tabular;

/// <summary>Finds later rows sharing a caller-defined key.</summary>
public static class DuplicateRowScanner
{
    /// <summary>
    /// Finds the later rows that share a key with an earlier row. Each result names the row twice: by its physical line, for a message
    /// (<see cref="DuplicateRow.LineNumber"/>), and by its index in <see cref="CsvDocument.Rows"/>, for code that reads the row
    /// (<see cref="DuplicateRow.RowIndex"/>). The two differ when a quoted field holds a line break, so never compute one from the other.
    /// </summary>
    /// <param name="document">The document.</param>
    /// <param name="keySelector">Selects a comparison key, or null to skip a row.</param>
    /// <param name="comparer">The key comparer; ordinal comparison is used when null.</param>
    /// <returns>The duplicate rows in document order, excluding the first row for each key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="document"/> or <paramref name="keySelector"/> is null.</exception>
    /// <remarks>Normalization and empty-key policy belong to the caller. Non-null empty keys participate in comparison.</remarks>
    public static IReadOnlyList<DuplicateRow> FindDuplicates(
        CsvDocument document,
        Func<CsvRow, string?> keySelector,
        IEqualityComparer<string>? comparer = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(keySelector);

        var seenKeys = new HashSet<string>(comparer ?? StringComparer.Ordinal);
        var duplicates = new List<DuplicateRow>();
        foreach (var (row, index) in document.Rows.Select((row, index) => (row, index)))
        {
            var key = keySelector(row);
            if (key is not null && !seenKeys.Add(key))
            {
                duplicates.Add(new DuplicateRow(row.LineNumber > 0 ? row.LineNumber : index + 2, index));
            }
        }

        return duplicates;
    }
}
