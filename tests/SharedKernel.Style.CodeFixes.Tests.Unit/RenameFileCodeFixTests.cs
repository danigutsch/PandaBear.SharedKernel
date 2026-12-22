namespace SharedKernel.Style.CodeFixes.Tests.Unit;

/// <summary>Tests the SKSTYLE016 code fix that renames a file to match its top-level type.</summary>
public sealed class RenameFileCodeFixTests
{
    [Fact]
    public async Task File_name_fix_renames_file_to_type_name()
    {
        // Arrange
        var scenario = await StyleFixScenario.AtMarker(
            "namespace Demo;\n\npublic sealed class Tour\n{\n}\n",
            Analyzers.StyleDiagnosticIds.FileNameMismatch,
            "public sealed class Tour");

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var document = fix.Solution.Projects.ShouldHaveSingleItem().Documents.ShouldHaveSingleItem();
        document.Name.ShouldBe("Tour.cs");
        document.FilePath.ShouldBe("/Tour.cs");
    }

    [Fact]
    public async Task File_name_fix_uses_type_parameters_when_plain_name_is_taken()
    {
        // Arrange
        var scenario = await StyleFixScenario.AtMarker(
            "namespace Demo;\n\npublic sealed class Box<T>\n{\n}\n",
            Analyzers.StyleDiagnosticIds.FileNameMismatch,
            "public sealed class Box<T>",
            otherDocument: ("Box.cs", "namespace Demo;\n\npublic sealed class Box\n{\n}\n"));

        // Act
        var fix = await scenario.ApplyOnlyFix();

        // Assert
        var documents = fix.Solution.Projects.ShouldHaveSingleItem().Documents;
        documents.ShouldContain(static document => document.Name == "Box{T}.cs");
    }

    [Fact]
    public async Task File_name_fix_is_not_offered_when_every_target_name_exists()
    {
        // Arrange
        var scenario = await StyleFixScenario.AtMarker(
            "namespace Demo;\n\npublic sealed class Tour\n{\n}\n",
            Analyzers.StyleDiagnosticIds.FileNameMismatch,
            "public sealed class Tour",
            otherDocument: ("Tour.cs", "namespace Demo;\n\npublic sealed class Other\n{\n}\n"));

        // Act
        var actions = await scenario.OfferFixes();

        // Assert
        actions.ShouldBeEmpty();
    }
}
