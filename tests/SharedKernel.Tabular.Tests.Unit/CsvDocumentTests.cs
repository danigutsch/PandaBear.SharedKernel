namespace SharedKernel.Tabular.Tests.Unit;

/// <summary>Tests for <see cref="CsvDocument"/> creation, parsing, header validation and row lookup by header.</summary>
public class CsvDocumentTests
{
    [Fact]
    public void Create_with_headers_and_row_exposes_both_collections()
    {
        // Arrange
        string[] headers = ["FirstName", "LastName", "Email"];
        CsvRow[] rows = [CsvRow.Create(["John", "Doe", "john.doe@example.com"])];

        // Act
        var documentResult = CsvDocument.Create(headers, rows);

        // Assert
        documentResult.ShouldBeSuccess();

        var document = documentResult.Value;
        document.Headers.ShouldBe(["FirstName", "LastName", "Email"]);

        document.Rows.ShouldHaveSingleItem().ShouldHaveValues("John", "Doe", "john.doe@example.com");
    }

    [Fact]
    public void Parse_with_header_and_row_parses_document()
    {
        // Arrange
        const string csvContent = "FirstName,LastName,Email\nJohn,Doe,john.doe@example.com";

        // Act
        var documentResult = CsvDocument.Parse(csvContent);

        // Assert
        documentResult.ShouldBeSuccess();

        var document = documentResult.Value;
        document.Headers.ShouldBe(["FirstName", "LastName", "Email"]);

        document.Rows.ShouldHaveSingleItem().ShouldHaveValues("John", "Doe", "john.doe@example.com");
    }

    [Fact]
    public void Parse_with_multiple_rows_parses_document()
    {
        // Arrange
        const string csvContent = "FirstName,LastName,Email\nJohn,Doe,john.doe@example.com\nJane,Smith,jane.smith@example.com\nAlice,Johnson,alice.johnson@example.com";

        // Act
        var documentResult = CsvDocument.Parse(csvContent);

        // Assert
        documentResult.ShouldBeSuccess();

        var document = documentResult.Value;
        document.Rows.Count.ShouldBe(3);

        document.Rows[0].ShouldHaveValues("John", "Doe", "john.doe@example.com");
        document.Rows[1].ShouldHaveValues("Jane", "Smith", "jane.smith@example.com");
        document.Rows[2].ShouldHaveValues("Alice", "Johnson", "alice.johnson@example.com");
    }

    [Fact]
    public void Create_with_rows_of_different_lengths_fails()
    {
        // Arrange
        var differentLengthRow = CsvRow.Create(["Alice", "alice.johnson@example.com"]);
        CsvRow[] rows =
        [
            CsvRow.Create(["John", "Doe", "john.doe@example.com"]),
            CsvRow.Create(["Jane", "Smith", "jane.smith@example.com"]),
            differentLengthRow
        ];

        // Act
        var documentResult = CsvDocument.Create(["FirstName", "LastName", "Email"], rows);

        // Assert
        documentResult.ShouldFailWithDetailContaining("All rows must have the same number of columns");
    }

    [Fact]
    public void Create_with_empty_headers_fails()
    {
        // Arrange
        string[] headers = [];
        CsvRow[] rows = [CsvRow.Create(["John", "Doe", "john.doe@example.com"])];

        // Act
        var documentResult = CsvDocument.Create(headers, rows);

        // Assert
        documentResult.ShouldFailWithDetailContaining("Headers must contain at least one column");
    }

    [Fact]
    public void Create_with_header_count_different_from_row_count_fails()
    {
        // Arrange
        string[] headers = ["FirstName", "LastName", "Email", "Phone"];
        CsvRow[] rows = [CsvRow.Create(["John", "Doe", "john.doe@example.com"])];

        // Act
        var documentResult = CsvDocument.Create(headers, rows);

        // Assert
        documentResult.ShouldFailWithDetailContaining("Header count must match row column count");
    }

    [Fact]
    public void Parse_with_missing_required_header_fails()
    {
        // Arrange
        const string csvContent = "FirstName,LastName\nJohn,Doe";
        string[] requiredHeaders = ["RequiredCode"];

        // Act
        var documentResult = CsvDocument.Parse(csvContent, requiredHeaders);

        // Assert
        documentResult.ShouldFailWithDetailContaining("Required header 'RequiredCode' is missing");
    }

    [Fact]
    public void Parse_with_empty_csvcontent_fails()
    {
        // Arrange
        const string csvContent = "";

        // Act
        var documentResult = CsvDocument.Parse(csvContent);

        // Assert
        documentResult.ShouldFailWithDetailContaining("Headers must contain at least one column");
    }

    [Fact]
    public void Parse_with_requiredheader_different_casing_and_whitespace_succeeds()
    {
        // Arrange
        const string csvContent = "FirstName,LastName,Email\nJohn,Doe,john.doe@example.com";
        string[] requiredHeaders = ["  email  "];

        // Act
        var documentResult = CsvDocument.Parse(csvContent, requiredHeaders);

        // Assert
        documentResult.ShouldBeSuccess();
    }

    [Fact]
    public void Parse_with_an_empty_data_row_kept_by_the_options_fails_validation()
    {
        // Arrange
        const string csvContent = "FirstName,LastName,Email\n\nJohn,Doe,john.doe@example.com";

        // Act
        var documentResult = CsvDocument.Parse(csvContent, options: new CsvParseOptions { SkipBlankLines = false });

        // Assert
        documentResult.ShouldFailWithDetailContaining("All rows must have the same number of columns");
    }

    [Fact]
    public void Parse_with_blank_requiredheadernames_ignores_them()
    {
        // Arrange
        const string csvContent = "FirstName,LastName,Email\nJohn,Doe,john.doe@example.com";
        string[] requiredHeaders = ["   ", "Email"];

        // Act
        var documentResult = CsvDocument.Parse(csvContent, requiredHeaders);

        // Assert
        documentResult.ShouldBeSuccess();
    }

    [Fact]
    public void Create_with_rows_of_different_lengths_includes_CSV_line_number_in_error_detail()
    {
        // Arrange
        CsvRow[] rows =
        [
            CsvRow.Create(["John", "Doe", "john.doe@example.com"]),
            CsvRow.Create(["Jane", "jane.smith@example.com"])
        ];

        // Act
        var documentResult = CsvDocument.Create(["FirstName", "LastName", "Email"], rows);

        // Assert
        documentResult.ShouldFailWithDetailContaining("line 3");
    }

    [Fact]
    public void String_indexer_with_existing_header_returns_row_value()
    {
        // Arrange
        var documentResult = CsvDocument.Create(
            headers: ["FirstName", "LastName", "Email"],
            rows: [CsvRow.Create(["John", "Doe", "john.doe@example.com"])]
        );

        var document = documentResult.Value;
        var row = document.Rows[0];

        // Act
        var email = row[document.Headers, "Email"];

        // Assert
        email.ShouldBe("john.doe@example.com");
    }

    [Fact]
    public void TryGetByHeader_with_missing_header_returns_false()
    {
        // Arrange
        var documentResult = CsvDocument.Create(
            headers: ["FirstName", "LastName", "Email"],
            rows: [CsvRow.Create(["John", "Doe", "john.doe@example.com"])]
        );

        var document = documentResult.Value;
        var row = document.Rows[0];

        // Act
        var success = row.TryGetByHeader(document.Headers, "RequiredCode", out var value);

        // Assert
        success.ShouldBeFalse();
        value.ShouldBeNull();
    }
}
