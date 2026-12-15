namespace SharedKernel.Tabular;

/// <summary>A row whose key an earlier row already used.</summary>
/// <param name="LineNumber">
/// The one-based physical line the row starts on, for a message to a person: <see cref="CsvRow.LineNumber"/>, or for a row made with
/// <see cref="CsvRow.Create"/> its position after a one-line header. A quoted field with a line break makes it larger than
/// <paramref name="RowIndex"/> plus two.
/// </param>
/// <param name="RowIndex">The zero-based index of the row in <see cref="CsvDocument.Rows"/>, for code that reads the row.</param>
public readonly record struct DuplicateRow(int LineNumber, int RowIndex);
