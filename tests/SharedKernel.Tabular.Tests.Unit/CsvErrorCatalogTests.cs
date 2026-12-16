using SharedKernel.Results;

namespace SharedKernel.Tabular.Tests.Unit;

/// <summary>Tests that the CSV parser errors are public and that a host can read them from the Tabular assembly's error catalog.</summary>
public sealed class CsvErrorCatalogTests
{
    [Fact]
    public void The_catalog_of_the_tabular_assembly_lists_every_parser_error_with_a_stable_identifier()
    {
        // Arrange
        var assemblies = new[] { typeof(CsvDocument).Assembly };

        // Act
        var identifiers = ResultErrorCatalog.Read(assemblies).Select(static entry => entry.Identifier).ToArray();

        // Assert
        identifiers.ShouldBe(
        [
            "sharedkernel-tabular-csverrors-headercountmustmatchrowcolumncount-int32",
            "sharedkernel-tabular-csverrors-headersmustcontainatleastonecolumn",
            "sharedkernel-tabular-csverrors-requiredheadermissing-string",
            "sharedkernel-tabular-csverrors-rowshaveinconsistentcolumncounts",
            "sharedkernel-tabular-csverrors-rowshaveinconsistentcolumncounts-int32",
            "sharedkernel-tabular-csverrors-textafterquotedfield-int32",
            "sharedkernel-tabular-csverrors-unterminatedquotedfield-int32",
        ]);
    }

    [Fact]
    public void A_parse_failure_carries_the_detail_that_the_public_error_defines()
    {
        // Arrange
        const string content = "Code,Note\nalpha,\"never closed";

        // Act
        var result = CsvDocument.Parse(content);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldBe(CsvErrors.UnterminatedQuotedField(2).ErrorDetails!.Detail);
    }
}
