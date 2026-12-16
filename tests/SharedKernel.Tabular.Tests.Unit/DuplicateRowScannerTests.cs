namespace SharedKernel.Tabular.Tests.Unit;

/// <summary>Tests for <see cref="DuplicateRowScanner"/> duplicate detection, comparer use and argument guards.</summary>
public sealed class DuplicateRowScannerTests
{
    [Fact]
    public void FindDuplicates_flags_only_later_normalized_duplicates()
    {
        // Arrange
        var document = CsvDocument.Parse("Code\nalpha\nALPHA\nbeta\nalpha").Value;

        // Act
        var duplicates = DuplicateRowScanner.FindDuplicates(
            document, row => row[0].ToUpperInvariant());

        // Assert
        duplicates.ShouldBe([new DuplicateRow(3, 1), new DuplicateRow(5, 3)]);
    }

    [Fact]
    public void FindDuplicates_uses_the_supplied_comparer()
    {
        // Arrange
        var document = CsvDocument.Parse("Code\nalpha\nALPHA").Value;

        // Act
        var duplicates = DuplicateRowScanner.FindDuplicates(
            document, row => row[0], StringComparer.OrdinalIgnoreCase);

        // Assert
        duplicates.ShouldHaveSingleItem().ShouldBe(new DuplicateRow(3, 1));
    }

    [Fact]
    public void FindDuplicates_keeps_key_selection_and_blank_policy_with_the_caller()
    {
        // Arrange
        var document = CsvDocument.Parse("Code,Name\n,one\n,two\nalpha,three\nalpha,four").Value;

        // Act
        var duplicates = DuplicateRowScanner.FindDuplicates(
            document, row => string.IsNullOrWhiteSpace(row[0]) ? null : row[0]);

        // Assert
        duplicates.ShouldHaveSingleItem().ShouldBe(new DuplicateRow(5, 3));
    }

    [Fact]
    public void FindDuplicates_does_not_normalize_or_skip_empty_keys_implicitly()
    {
        // Arrange
        var document = CsvDocument.Parse("Code,Name\n,one\n,two\nalpha,three\nALPHA,four").Value;

        // Act
        var duplicates = DuplicateRowScanner.FindDuplicates(document, row => row[0]);

        // Assert
        duplicates.ShouldHaveSingleItem().ShouldBe(new DuplicateRow(3, 1));
    }

    [Fact]
    public void FindDuplicates_guards_document_and_selector()
    {
        // Arrange
        var document = CsvDocument.Parse("Code").Value;
        Action missingDocument = () => DuplicateRowScanner.FindDuplicates(null!, row => row[0]);
        Action missingSelector = () => DuplicateRowScanner.FindDuplicates(document, null!);

        // Act, Assert
        missingDocument.ShouldThrow<ArgumentNullException>();
        missingSelector.ShouldThrow<ArgumentNullException>();
    }

    [Fact]
    public void FindDuplicates_gives_the_row_index_that_reads_the_row_when_a_quoted_field_holds_a_line_break()
    {
        // Arrange
        var document = CsvDocument.Parse("Code,Note\nalpha,\"two\nlines\"\nbeta,x\nalpha,y").ShouldBeSuccess();

        // Act
        var duplicate = DuplicateRowScanner.FindDuplicates(document, row => row[0]).ShouldHaveSingleItem();

        var rowsPastTheLine = duplicate.LineNumber - 2;

        // Assert
        duplicate.LineNumber.ShouldBe(5);
        duplicate.RowIndex.ShouldBe(2);
        document.Rows[duplicate.RowIndex][1].ShouldBe("y");
        rowsPastTheLine.ShouldBeGreaterThanOrEqualTo(document.Rows.Count, "line number minus two points past the rows after a multiline field");
    }

    [Fact]
    public void FindDuplicates_numbers_a_row_made_in_code_after_a_one_line_header()
    {
        // Arrange
        var document = CsvDocument.Create(["Code"], [CsvRow.Create(["a"]), CsvRow.Create(["a"])]).ShouldBeSuccess();

        // Act
        var duplicates = DuplicateRowScanner.FindDuplicates(document, row => row[0]);

        // Assert
        duplicates.ShouldBe([new DuplicateRow(3, 1)]);
    }
}
