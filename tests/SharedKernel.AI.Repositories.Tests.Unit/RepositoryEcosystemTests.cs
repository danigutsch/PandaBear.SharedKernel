namespace SharedKernel.AI.Repositories.Tests.Unit;

/// <summary>Guards how the package ecosystems of a repository are found from its file names.</summary>
public sealed class RepositoryEcosystemTests
{
    [Theory]
    [InlineData("src/App/App.csproj", "dotnet")]
    [InlineData("App.slnx", "dotnet")]
    [InlineData("global.json", "dotnet")]
    [InlineData("web/package.json", "npm")]
    [InlineData("pyproject.toml", "python")]
    [InlineData("crates/core/Cargo.toml", "rust")]
    [InlineData("go.mod", "go")]
    public void Each_marker_file_names_its_ecosystem(string path, string expected)
    {
        // Act
        var ecosystems = RepositoryEcosystem.Detect([path]);

        // Assert
        ecosystems.ShouldHaveSingleItem().Id.ShouldBe(expected);
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("src/package.json.md")]
    [InlineData("src/my-global.json")]
    [InlineData("src/App.csproj/readme.txt")]
    [InlineData("src/cargo.toml")]
    [InlineData("csproj")]
    public void Other_files_name_no_ecosystem(string path)
    {
        // Act
        var ecosystems = RepositoryEcosystem.Detect([path]);

        // Assert
        ecosystems.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("node_modules/left-pad/package.json")]
    [InlineData("web/node_modules/left-pad/package.json")]
    [InlineData("vendor/github.com/pkg/errors/go.mod")]
    [InlineData("third_party/zlib/Cargo.toml")]
    [InlineData("Third_Party/zlib/Cargo.toml")]
    [InlineData("web/bower_components/jquery/package.json")]
    [InlineData("tools/.venv/lib/site-packages/pkg/pyproject.toml")]
    public void A_marker_file_below_a_vendored_directory_is_skipped(string path)
    {
        // Act
        var ecosystems = RepositoryEcosystem.Detect([path]);

        // Assert
        ecosystems.ShouldBeEmpty();
    }

    [Fact]
    public void A_file_whose_name_only_starts_like_a_vendored_directory_counts()
    {
        // Act
        var ecosystems = RepositoryEcosystem.Detect(["vendoring/go.mod"]);

        // Assert
        ecosystems.ShouldHaveSingleItem().ShouldBe(RepositoryEcosystem.Go);
    }

    [Fact]
    public void Several_ecosystems_are_listed_once_each_in_catalog_order()
    {
        // Act
        var ecosystems = RepositoryEcosystem.Detect(["go.mod", "web/package.json", "src/A/A.csproj", "src/B/B.csproj", "tools/go.mod"]);

        // Assert
        ecosystems.ShouldBe([RepositoryEcosystem.Dotnet, RepositoryEcosystem.Npm, RepositoryEcosystem.Go]);
    }

    [Theory]
    [InlineData("dotnet", true)]
    [InlineData("npm", true)]
    [InlineData("python", true)]
    [InlineData("rust", true)]
    [InlineData("go", true)]
    [InlineData("Dotnet", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void An_ecosystem_is_looked_up_by_its_exact_ID(string? text, bool expected)
    {
        // Act
        var found = RepositoryEcosystem.TryParse(text, out var ecosystem);

        // Assert
        found.ShouldBe(expected);
        var id = ecosystem?.Id;
        id.ShouldBe(expected ? text : null);
    }

    [Fact]
    public void Detection_needs_paths()
    {
        // Act
        Action detect = () => RepositoryEcosystem.Detect(null!);

        // Assert
        detect.ShouldThrow<ArgumentNullException>().ParamName.ShouldBe("paths");
    }
}
