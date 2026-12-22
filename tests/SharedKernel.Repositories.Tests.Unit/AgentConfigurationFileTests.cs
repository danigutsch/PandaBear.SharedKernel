using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Guards the settings that a repository gives to coding agents.</summary>
public sealed class AgentConfigurationFileTests
{
    private const string Digest = "@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";
    private const string Valid = $$"""
        {
          "version": 1,
          "image": "registry.example/sdk:11.0{{Digest}}",
          "setup": [["dotnet", "restore", "--locked-mode"]],
          "test": ["dotnet", "test", "--no-restore"],
          "testPaths": ["tests", "src/App.Tests"],
          "checks": [{ "name": "format", "command": ["dotnet", "format", "--verify-no-changes"] }]
        }
        """;

    [Fact]
    public void Valid_settings_are_read()
    {
        // Act
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(Valid));

        // Assert
        configuration.Image.ShouldBe("registry.example/sdk:11.0" + Digest);
        configuration.Setup.ShouldHaveSingleItem().ShouldBe(["dotnet", "restore", "--locked-mode"]);
        configuration.Test.ShouldBe(["dotnet", "test", "--no-restore"]);
        configuration.TestPaths.ShouldBe(["tests", "src/App.Tests"]);
        var check = configuration.Checks.ShouldHaveSingleItem();
        check.Name.ShouldBe("format");
        check.Command.ShouldBe(["dotnet", "format", "--verify-no-changes"]);
    }

    [Theory]
    [InlineData("tests", true)]
    [InlineData("tests/App.Tests/CsvTests.cs", true)]
    [InlineData("src/App.Tests/CsvTests.cs", true)]
    [InlineData("tests-helper/Csv.cs", false)]
    [InlineData("src/App/Csv.cs", false)]
    [InlineData("Tests/CsvTests.cs", false)]
    public void A_path_is_a_test_path_only_below_a_configured_one(string path, bool expected)
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(Valid));

        // Act
        var isTestPath = configuration.IsTestPath(path);

        // Assert
        isTestPath.ShouldBe(expected);
    }

    [Theory]
    [InlineData("tests/../src/Csv.cs")]
    [InlineData("/tests/Csv.cs")]
    [InlineData("tests//Csv.cs")]
    [InlineData("tests\\Csv.cs")]
    [InlineData("")]
    public void An_unclear_path_gets_no_answer_because_either_one_could_allow_a_change(string path)
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(Valid));

        // Act
        Action ask = () => configuration.IsTestPath(path);

        // Assert
        ask.ShouldThrow<ArgumentException>().ParamName.ShouldBe("path");
    }

    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "$.version")]
    [InlineData(Digest, "", "$.image")]
    [InlineData("[[\"dotnet\", \"restore\", \"--locked-mode\"]]", "[[]]", "$.setup[0]")]
    [InlineData("[\"dotnet\", \"test\", \"--no-restore\"]", "[]", "$.test")]
    [InlineData("[\"dotnet\", \"test\", \"--no-restore\"]", "[\" \"]", "$.test")]
    [InlineData("\"--no-restore\"", "\"a\\u0000b\"", "$.test")]
    [InlineData("[\"tests\", \"src/App.Tests\"]", "[]", "$.testPaths")]
    [InlineData("\"src/App.Tests\"", "\"../other\"", "$.testPaths[1]")]
    [InlineData("\"src/App.Tests\"", "\".\"", "$.testPaths[1]")]
    [InlineData("\"name\": \"format\"", "\"name\": \" \"", "$.checks[0].name")]
    [InlineData("\"name\": \"format\"", "\"name\": \"two\\nlines\"", "$.checks[0].name")]
    [InlineData("[\"dotnet\", \"format\", \"--verify-no-changes\"]", "[]", "$.checks[0].command")]
    [InlineData("\"version\": 1,", "\"version\": 1, \"tests\": [],", "$")]
    [InlineData("\"checks\"", "\"check\"", "$")]
    public void Invalid_settings_name_the_file_and_the_place(string from, string to, string path)
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(Valid.Replace(from, to, StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        var message = parse.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldStartWith(".config/sharedkernel-agents.json", StringComparison.Ordinal);
        message.ShouldContain(path, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_checks_cannot_have_the_same_name()
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(Valid.Replace("\"checks\": [", "\"checks\": [{ \"name\": \"Format\", \"command\": [\"true\"] }, ", StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        parse.ShouldThrow<InvalidOperationException>().Message.ShouldContain("$.checks[1].name", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_file_is_read_from_a_repository()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();
        workspace.WriteFile(AgentConfigurationFile.RelativePath, Valid);

        // Act
        var configuration = await AgentConfigurationFile.Read(workspace.RootPath, TestContext.Current.CancellationToken);

        // Assert
        configuration.TestPaths.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_repository_without_the_file_is_named_as_such()
    {
        // Arrange
        using var workspace = new TemporaryRepoConfigWorkspace();

        // Act
        Func<Task> read = async () => await AgentConfigurationFile.Read(workspace.RootPath, TestContext.Current.CancellationToken);

        // Assert
        var exception = await read.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe(".config/sharedkernel-agents.json does not exist.");
    }
}
