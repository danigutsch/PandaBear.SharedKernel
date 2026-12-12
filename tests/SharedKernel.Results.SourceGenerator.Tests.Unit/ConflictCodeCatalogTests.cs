namespace SharedKernel.Results.SourceGenerator.Tests.Unit;

/// <summary>Tests that the error catalog lists a conflict under the code that its factory call passes.</summary>
public sealed class ConflictCodeCatalogTests
{
    private const string Source = """
        namespace Demo
        {
            public static class TourErrors
            {
                public const string AlreadyCreatedCode = "already_created";

                public static Result Literal() => Result.Conflict("The tour exists.", "already_created");

                public static Result Constant() => Result.Conflict("The tour exists.", AlreadyCreatedCode);

                public static Result<int> Named() => Result.Conflict<int>(code: AlreadyCreatedCode, detail: "The tour exists.");

                public static Result Generic() => Result.Conflict("The tour exists.");

                public static Result RunTime(string code) => Result.Conflict("The tour exists.", code);
            }
        }
        """;

    [Theory]
    [InlineData("Literal", "already_created")]
    [InlineData("Constant", "already_created")]
    [InlineData("Named", "already_created")]
    [InlineData("Generic", ResultErrorCodes.Conflict)]
    [InlineData("RunTime", "{code}")]
    public void A_conflict_is_listed_with_the_code_it_passes(string member, string expectedCode)
    {
        // Arrange
        var assembly = GeneratorTestHarness.LoadGeneratedAssembly(Source, "Catalog.ConflictCode." + member);

        // Act
        var entry = ResultErrorCatalog.Read([assembly]).Where(candidate => candidate.MemberName == member).ShouldHaveSingleItem();

        // Assert
        entry.Status.ShouldBe(ResultStatus.Conflict);
        entry.Code.ShouldBe(expectedCode);
        entry.DetailTemplate.ShouldBe("The tour exists.");
    }
}
