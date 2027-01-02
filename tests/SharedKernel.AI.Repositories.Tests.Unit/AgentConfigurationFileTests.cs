using System.Text;

namespace SharedKernel.AI.Repositories.Tests.Unit;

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

    private const string ValidVersion2 = $$"""
        {
          "version": 2,
          "image": "registry.example/sdk:11.0{{Digest}}",
          "setup": [],
          "test": ["dotnet", "test", "--no-restore"],
          "testPaths": ["tests"],
          "checks": [],
          "ecosystems": ["dotnet", "npm"],
          "riskPaths": { "auth": ["src/App/Auth/**", "**/*Token*.cs"], "billing": ["src/Billing/**"] },
          "scans": [{ "name": "analyzers", "command": ["dotnet", "build", "--no-restore"], "sarif": "artifacts/build.sarif" }],
          "restoreHosts": ["packages.example.org"],
          "skills": { "disabled": ["legacy-notes"] }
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
    [InlineData("\"version\": 1", "\"version\": 3", "$.version")]
    [InlineData("\"version\": 1", "\"version\": 0", "$.version")]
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
        using var workspace = new TemporaryDirectory();
        var file = Path.Combine(workspace.Path, AgentConfigurationFile.RelativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, Valid, TestContext.Current.CancellationToken);

        // Act
        var configuration = await AgentConfigurationFile.Read(workspace.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.TestPaths.Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_repository_without_the_file_is_named_as_such()
    {
        // Arrange
        using var workspace = new TemporaryDirectory();

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(async () => await AgentConfigurationFile.Read(workspace.Path, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldBe(".config/sharedkernel-agents.json does not exist.");
    }

    [Fact]
    public void Version_1_settings_get_the_defaults_of_the_later_fields()
    {
        // Act
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(Valid));

        // Assert
        configuration.Ecosystems.ShouldBeEmpty();
        configuration.RiskPaths.ShouldBeEmpty();
        configuration.Scans.ShouldBeEmpty();
        configuration.RestoreHosts.ShouldBeEmpty();
        configuration.Skills.Disabled.ShouldBeEmpty();
    }

    [Fact]
    public void Version_2_settings_are_read()
    {
        // Act
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(ValidVersion2));

        // Assert
        configuration.Version.ShouldBe(2);
        configuration.Ecosystems.ShouldBe(["dotnet", "npm"]);
        configuration.RiskPaths.Keys.Order(StringComparer.Ordinal).ToArray().ShouldBe(["auth", "billing"]);
        configuration.RiskPaths["auth"].ShouldBe(["src/App/Auth/**", "**/*Token*.cs"]);
        var scan = configuration.Scans.ShouldHaveSingleItem();
        scan.Name.ShouldBe("analyzers");
        scan.Command.ShouldBe(["dotnet", "build", "--no-restore"]);
        scan.Sarif.ShouldBe("artifacts/build.sarif");
        configuration.RestoreHosts.ShouldBe(["packages.example.org"]);
        configuration.Skills.Disabled.ShouldBe(["legacy-notes"]);
    }

    [Fact]
    public void Version_2_settings_need_none_of_the_later_fields()
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(Valid.Replace("\"version\": 1", "\"version\": 2", StringComparison.Ordinal));

        // Act
        var configuration = AgentConfigurationFile.Parse(content);

        // Assert
        configuration.Ecosystems.ShouldBeEmpty();
        configuration.Scans.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"ecosystems\": [\"dotnet\"]", "$.ecosystems")]
    [InlineData("\"riskPaths\": { \"auth\": [\"src/**\"] }", "$.riskPaths")]
    [InlineData("\"scans\": [{ \"name\": \"a\", \"command\": [\"true\"], \"sarif\": \"a.sarif\" }]", "$.scans")]
    [InlineData("\"restoreHosts\": [\"packages.example.org\"]", "$.restoreHosts")]
    [InlineData("\"skills\": { \"disabled\": [\"notes\"] }", "$.skills")]
    public void A_version_1_file_cannot_use_a_later_field(string field, string path)
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(Valid.Replace("\"version\": 1,", "\"version\": 1, " + field + ",", StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        var message = parse.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldContain(path + " needs version 2", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[\"dotnet\", \"npm\"]", "[\"dotnet\", \"cobol\"]", "$.ecosystems[1]")]
    [InlineData("[\"dotnet\", \"npm\"]", "[\"npm\", \"npm\"]", "$.ecosystems[1]")]
    [InlineData("[\"dotnet\", \"npm\"]", "null", "$.ecosystems")]
    [InlineData("\"auth\":", "\"Auth\":", "$.riskPaths.Auth")]
    [InlineData("\"auth\":", "\"\":", "$.riskPaths.")]
    [InlineData("\"auth\":", "\"a b\":", "$.riskPaths.a b")]
    [InlineData("[\"src/Billing/**\"]", "[]", "$.riskPaths.billing")]
    [InlineData("\"src/Billing/**\"", "\"/src/Billing\"", "$.riskPaths.billing[0]")]
    [InlineData("\"src/Billing/**\"", "\"src/../Billing\"", "$.riskPaths.billing[0]")]
    [InlineData("\"src/Billing/**\"", "\"src/Billing**\"", "$.riskPaths.billing[0]")]
    [InlineData("\"src/Billing/**\"", "\"src\\\\Billing\"", "$.riskPaths.billing[0]")]
    [InlineData("\"name\": \"analyzers\"", "\"name\": \" \"", "$.scans[0].name")]
    [InlineData("[\"dotnet\", \"build\", \"--no-restore\"]", "[]", "$.scans[0].command")]
    [InlineData("\"artifacts/build.sarif\"", "\"../build.sarif\"", "$.scans[0].sarif")]
    [InlineData("\"artifacts/build.sarif\"", "\"/tmp/build.sarif\"", "$.scans[0].sarif")]
    [InlineData("\"packages.example.org\"", "\"Packages.example.org\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"packages.example.org:8443\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"https://packages.example.org\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"*.example.org\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"10.0.0.1\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"[::1]\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"localhost\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"example.org.\"", "$.restoreHosts[0]")]
    [InlineData("\"packages.example.org\"", "\"packages.example.org\", \"packages.example.org\"", "$.restoreHosts[1]")]
    [InlineData("\"legacy-notes\"", "\"Legacy\"", "$.skills.disabled[0]")]
    [InlineData("\"legacy-notes\"", "\"-notes\"", "$.skills.disabled[0]")]
    [InlineData("\"legacy-notes\"", "\"legacy--notes\"", "$.skills.disabled[0]")]
    [InlineData("\"legacy-notes\"", "\"\"", "$.skills.disabled[0]")]
    [InlineData("{ \"disabled\": [\"legacy-notes\"] }", "{ }", "$.skills")]
    [InlineData("\"disabled\"", "\"enabled\"", "$.skills")]
    public void Invalid_version_2_settings_name_the_file_and_the_place(string from, string to, string path)
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(ValidVersion2.Replace(from, to, StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        var message = parse.ShouldThrow<InvalidOperationException>().Message;
        message.ShouldStartWith(".config/sharedkernel-agents.json", StringComparison.Ordinal);
        message.ShouldContain(path, StringComparison.Ordinal);
    }

    [Fact]
    public void Two_scans_cannot_have_the_same_name()
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(ValidVersion2.Replace("\"scans\": [", "\"scans\": [{ \"name\": \"Analyzers\", \"command\": [\"true\"], \"sarif\": \"a.sarif\" }, ", StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        parse.ShouldThrow<InvalidOperationException>().Message.ShouldContain("$.scans[1].name", StringComparison.Ordinal);
    }

    [Fact]
    public void Two_risk_classes_cannot_differ_only_in_what_a_reader_would_miss()
    {
        // Arrange
        var content = Encoding.UTF8.GetBytes(ValidVersion2.Replace("\"billing\":", "\"auth\":", StringComparison.Ordinal));

        // Act
        Action parse = () => AgentConfigurationFile.Parse(content);

        // Assert
        parse.ShouldThrow<InvalidOperationException>().Message.ShouldStartWith(".config/sharedkernel-agents.json", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("src/App/Auth/Login.cs", "auth")]
    [InlineData("src/App/Auth/Deep/Er/Login.cs", "auth")]
    [InlineData("src/app/auth/login.cs", "auth")]
    [InlineData("tests/RefreshTokenTests.cs", "auth")]
    [InlineData("Token.cs", "auth")]
    [InlineData("src/Billing/Invoice.cs", "billing")]
    public void A_path_has_the_risk_classes_whose_patterns_match_it(string path, string expected)
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(ValidVersion2));

        // Act
        var classes = configuration.RiskClasses(path);

        // Assert
        classes.ShouldHaveSingleItem().ShouldBe(expected);
    }

    [Theory]
    [InlineData("src/App/Auth")]
    [InlineData("src/App/Authority/Login.cs")]
    [InlineData("src/Token.csx")]
    [InlineData("README.md")]
    public void A_path_that_no_pattern_matches_has_no_risk_class(string path)
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(ValidVersion2));

        // Act
        var classes = configuration.RiskClasses(path);

        // Assert
        classes.ShouldBeEmpty();
    }

    [Fact]
    public void A_path_in_two_classes_has_both_in_name_order()
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(ValidVersion2));

        // Act
        var classes = configuration.RiskClasses("src/Billing/PaymentToken.cs");

        // Assert
        classes.ShouldBe(["auth", "billing"]);
    }

    [Fact]
    public void An_unclear_path_gets_no_risk_class_answer()
    {
        // Arrange
        var configuration = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(ValidVersion2));

        // Act
        Action ask = () => configuration.RiskClasses("src/../Billing/Invoice.cs");

        // Assert
        ask.ShouldThrow<ArgumentException>().ParamName.ShouldBe("path");
    }
}
