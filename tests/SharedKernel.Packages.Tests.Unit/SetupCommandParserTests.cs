namespace SharedKernel.Packages.Tests.Unit;

/// <summary>Tests the validation of <c>setup.commands</c>.</summary>
[Trait(TestTraitNames.CapabilityName, "Packages")]
public sealed class SetupCommandParserTests
{
    private const string Valid =
        """{"name":"machine","phase":"afterPackages","unless":{"program":"/opt/vm/bin/vm","arguments":["list"],"hasOutput":true},"run":{"program":"~/bin/vm","arguments":["init","~","$HOME",""]}}""";

    private const string PathRule =
        "must be an absolute path or one that starts with ~/, of at most 1024 characters, without control characters and without empty, '.', or '..' segments.";

    [Fact]
    public async Task A_command_is_read_with_its_arguments_unchanged()
    {
        // Act
        var configuration = await SetupSections.Read($$""" "setup":{"commands":[{{Valid}}]}""");

        // Assert
        var command = configuration.Setup.Commands.ShouldHaveSingleItem();
        command.Name.ShouldBe("machine");
        command.Phase.ShouldBe(SetupCommand.AfterPackages);
        command.Unless.Program.ShouldBe("/opt/vm/bin/vm");
        command.Run.Arguments.ShouldNotBeNull().ShouldBe(["init", "~", "$HOME", ""]);
        command.Run.ToString().ShouldBe("~/bin/vm init ~ $HOME \"\"");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"commands":[]}""")]
    public async Task An_empty_section_declares_no_command(string section)
    {
        // Act
        var configuration = await SetupSections.Read($"\"setup\":{section}");

        // Assert
        configuration.Setup.Commands.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("\"name\":\"machine\"", "\"name\":\"a machine\"", "[0].name must start with a letter or digit and hold at most 100 letters, digits, '.', '_', and '-'.")]
    [InlineData("afterPackages", "after", "[0].phase must be \"beforePackages\" or \"afterPackages\".")]
    [InlineData("/opt/vm/bin/vm", "vm", "[0].unless.program " + PathRule)]
    [InlineData("/opt/vm/bin/vm", "", "[0].unless.program " + PathRule)]
    [InlineData("/opt/vm/bin/vm", "/", "[0].unless.program " + PathRule)]
    [InlineData("/opt/vm/bin/vm", "/opt//vm", "[0].unless.program " + PathRule)]
    [InlineData("/opt/vm/bin/vm", "/opt/../vm", "[0].unless.program " + PathRule)]
    [InlineData("/opt/vm/bin/vm", "/opt/\\u0007vm", "[0].unless.program " + PathRule)]
    [InlineData("~/bin/vm", "~", "[0].run.program " + PathRule)]
    [InlineData("~/bin/vm", "~/", "[0].run.program " + PathRule)]
    [InlineData("~/bin/vm", "~other/bin/vm", "[0].run.program " + PathRule)]
    [InlineData("~/bin/vm", "$HOME/bin/vm", "[0].run.program " + PathRule)]
    [InlineData("\"init\"", "\"in\\nit\"", "[0].run.arguments[0] must be a text of at most 4096 characters without control characters.")]
    [InlineData("\"init\"", "null", "[0].run.arguments[0] must be a text of at most 4096 characters without control characters.")]
    [InlineData("\"hasOutput\":true", "\"hasOutput\":false", "[0].unless.hasOutput must be true when it is present.")]
    [InlineData("\"hasOutput\":true", "\"hasOutput\":true,\"outputStartsWith\":\"vm\"", "[0].unless must not hold both outputStartsWith and hasOutput.")]
    [InlineData("\"hasOutput\":true", "\"outputStartsWith\":\"\"", "[0].unless.outputStartsWith must hold 1 to 256 characters without control characters.")]
    public async Task An_invalid_value_is_refused_with_its_path(string value, string replacement, string expected)
    {
        // Act
        var refusal = await SetupSections.ReadInvalid($$"""{"commands":[{{Valid.Replace(value, replacement, StringComparison.Ordinal)}}]}""", "setup");

        // Assert
        refusal.ShouldBe($".config/sharedkernel-packages.json: $.setup.commands{expected}");
    }

    [Theory]
    [InlineData("""{"commands":[{"name":"machine","phase":"afterPackages","run":{"program":"/bin/true"}}]}""")]
    [InlineData("""{"commands":[{"name":"machine","phase":"afterPackages","unless":{"program":"/bin/true"}}]}""")]
    [InlineData("""{"commands":[{"name":"machine","phase":"afterPackages","unless":{"program":"/bin/true"},"run":{"program":"/bin/true","elevated":true}}]}""")]
    [InlineData("""{"commands":[null]}""")]
    [InlineData("""{"steps":[]}""")]
    public async Task A_missing_or_unknown_property_is_refused(string section)
    {
        // Act
        var refusal = await SetupSections.ReadRefusal($"\"setup\":{section}");

        // Assert
        refusal.ShouldNotBeNull().ShouldContain("$.setup", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_repeated_name_is_refused()
    {
        // Act
        var refusal = await SetupSections.ReadInvalid($$"""{"commands":[{{Valid}},{{Valid}}]}""", "setup");

        // Assert
        refusal.ShouldBe(".config/sharedkernel-packages.json: $.setup.commands[1] repeats machine.");
    }

    [Fact]
    public async Task Too_many_commands_or_arguments_are_refused()
    {
        // Arrange
        var commands = string.Join(',', Enumerable.Range(0, 33).Select(static index => Valid.Replace("\"machine\"", $"\"machine{index}\"", StringComparison.Ordinal)));
        var arguments = string.Join(',', Enumerable.Repeat("\"x\"", 65));

        // Act
        var tooManyCommands = await SetupSections.ReadInvalid($$"""{"commands":[{{commands}}]}""", "setup");
        var tooManyArguments = await SetupSections.ReadInvalid($$"""{"commands":[{{Valid.Replace("[\"list\"]", $"[{arguments}]", StringComparison.Ordinal)}}]}""", "setup");

        // Assert
        tooManyCommands.ShouldBe(".config/sharedkernel-packages.json: $.setup.commands must hold at most 32 commands.");
        tooManyArguments.ShouldBe(".config/sharedkernel-packages.json: $.setup.commands[0].unless.arguments must hold at most 64 arguments.");
    }
}
