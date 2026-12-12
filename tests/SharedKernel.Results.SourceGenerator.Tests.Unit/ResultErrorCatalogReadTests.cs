using System.Reflection;

namespace SharedKernel.Results.SourceGenerator.Tests.Unit;

/// <summary>
/// Tests that <see cref="ResultErrorCatalog.Read(IEnumerable{Assembly})"/> reads the catalogs that the generator emits into
/// compiled assemblies.
/// </summary>
public sealed class ResultErrorCatalogReadTests
{
    [Fact]
    public void Read_orders_the_entries_of_every_assembly_by_identifier()
    {
        // Arrange
        var users = GeneratorTestHarness.LoadGeneratedAssembly(
            """
            namespace Beta
            {
                public static class UserErrors
                {
                    public static Result Missing() => Result.NotFound("User was not found.");
                }
            }

            namespace Delta
            {
                public static class UserErrors
                {
                    public static Result Missing() => Result.NotFound("User was not found.");
                }
            }
            """,
            "Catalog.Read.Order.Users");
        var orders = GeneratorTestHarness.LoadGeneratedAssembly(
            """
            namespace Alpha
            {
                public static class OrderErrors
                {
                    public static Result Late() => Result.Conflict("Order is late.");
                }
            }

            namespace Gamma
            {
                public static class OrderErrors
                {
                    public static Result Late() => Result.Conflict("Order is late.");
                }
            }
            """,
            "Catalog.Read.Order.Orders");

        // Act
        var entries = ResultErrorCatalog.Read([users, orders]);

        // Assert
        string[] identifiers = [.. entries.Select(static entry => entry.Identifier)];
        identifiers.ShouldBe(
            [
                "alpha-ordererrors-late",
                "beta-usererrors-missing",
                "delta-usererrors-missing",
                "gamma-ordererrors-late",
            ],
            "entries from all assemblies are merged and ordered by ordinal identifier");
        var late = entries[0];
        late.ProviderType.ShouldBe("Alpha.OrderErrors");
        late.MemberName.ShouldBe("Late");
        late.Status.ShouldBe(ResultStatus.Conflict);
        late.Code.ShouldBe("conflict");
        late.DetailTemplate.ShouldBe("Order is late.");
    }

    [Fact]
    public void Read_rejects_an_identifier_that_two_assemblies_declare()
    {
        // Arrange
        const string source = """
            namespace Demo;

            public static class UserErrors
            {
                public static Result Missing() => Result.NotFound("User was not found.");
            }
            """;
        var first = GeneratorTestHarness.LoadGeneratedAssembly(source, "Catalog.Read.Duplicate.First");
        var second = GeneratorTestHarness.LoadGeneratedAssembly(source, "Catalog.Read.Duplicate.Second");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => ResultErrorCatalog.Read([first, second])));

        // Assert
        exception.Message.ShouldContain("Duplicate error catalog identifier 'demo-usererrors-missing'", StringComparison.Ordinal);
    }

    [Fact]
    public void Read_returns_no_entries_for_an_assembly_without_a_provider()
    {
        // Arrange
        var assembly = GeneratorTestHarness.LoadGeneratedAssembly(
            """
            namespace Demo;

            public static class UserMessages
            {
                public static string Greeting() => "hello";
            }
            """,
            "Catalog.Read.NoProvider");

        // Act
        var entries = ResultErrorCatalog.Read([assembly]);

        // Assert
        entries.ShouldBeEmpty("an assembly without error providers has no generated catalog");
    }

    [Fact]
    public void Read_returns_no_entries_for_no_assemblies()
    {
        // Act
        var entries = ResultErrorCatalog.Read([]);

        // Assert
        entries.ShouldBeEmpty();
    }

    [Fact]
    public void Read_rejects_a_provider_that_does_not_implement_the_provider_interface()
    {
        // Arrange
        var assembly = GeneratorTestHarness.LoadAssembly(
            """
            [assembly: ResultErrorCatalogProvider(typeof(Demo.HandWrittenProvider))]

            namespace Demo
            {
                public sealed class HandWrittenProvider
                {
                    public System.Collections.Generic.IReadOnlyList<ResultErrorCatalogEntry> Entries => [];
                }
            }
            """,
            "Catalog.Read.HandWritten");

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>((Func<object?>)(() => ResultErrorCatalog.Read([assembly])));

        // Assert
        exception.Message.ShouldContain("Demo.HandWrittenProvider", StringComparison.Ordinal);
        exception.Message.ShouldContain(nameof(IResultErrorCatalogProvider), StringComparison.Ordinal);
    }

    [Fact]
    public void Read_rejects_a_null_assembly_sequence()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentNullException>((Func<object?>)(() => ResultErrorCatalog.Read(null!)));

        // Assert
        exception.ParamName.ShouldBe("assemblies");
    }

    [Fact]
    public void Read_rejects_a_null_assembly()
    {
        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<ArgumentException>((Func<object?>)(() => ResultErrorCatalog.Read([null!])));

        // Assert
        exception.ParamName.ShouldBe("assemblies");
    }
}
