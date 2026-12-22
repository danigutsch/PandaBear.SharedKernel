using static SharedKernel.Inventory.Tool.Tests.Component.PlacementSite;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the mode is data and that a declaration is validated completely before any decision is taken.</summary>
public sealed class PlacementDeclarationTests
{
    [Theory]
    [InlineData("mode: unconstrained", "", 0, "svc: alpha (unconstrained")]
    [InlineData("mode: constrained", "", 0, "svc: beta (constrained")]
    [InlineData("mode: constrained", "unconstrained", 0, "svc: alpha (unconstrained")]
    [InlineData("mode: unconstraind", "constrained", 0, "svc: beta (constrained")]
    [InlineData("", "constrained", 0, "svc: beta (constrained")]
    public async Task The_mode_comes_from_the_declaration_unless_it_is_overridden_even_when_the_declared_one_is_broken(string modeLine, string over, int exit, string answer)
    {
        // Arrange
        string[] option = string.IsNullOrEmpty(over) ? [] : ["--mode", over];

        // Act
        var run = await Run(Document(Row("svc", "{pin: igpu_transcode}"), mode: modeLine), ["advise", "--service", "svc", .. option]);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldBe(exit, run.Error);
        run.Output.ShouldStartWith(answer, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("", "missing")]
    [InlineData("mode: unconstraind", "'unconstraind'")]
    [InlineData("mode: [a]", "missing")]
    public async Task A_missing_or_misspelt_mode_is_refused_for_the_full_run_and_for_one_service(string modeLine, string shown)
    {
        // Act, Assert
        foreach (var verb in new[] { new[] { "check" }, ["advise", "--service", "svc"] })
        {
            var run = await Run(Document(Row("svc", "{}"), mode: modeLine), verb);
            run.ShouldNotLeakSecrets();

            run.ShouldBeRefusedWithoutStandardOutput();
            run.Error.ShouldContain($"mode must be one of ['constrained', 'unconstrained'], not {shown} (--mode overrides it for one run)", StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_unknown_mode_option_is_refused_by_the_command_line()
    {
        // Act
        var run = await Run(Document(Row("svc", "{}")), "check", "--mode", "someday");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ExitCode.ShouldNotBe(0);
        run.Error.ShouldContain("someday", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 2\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\nextra: 1\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b}\nfacts: {}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: a}\nfacts: {}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: 'c d'}\nfacts: {}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: [x]\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {'a b': {}}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {x: {}, x: {}}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\ndeclared: {x: y}\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\ndeclared: [{service: x, host: elsewhere, source: s}]\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\ndeclared: [{service: x, host: a}]\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: {}\ndeclared: [{service: x, host: a, source: s, movable: maybe}]\n")]
    [InlineData("version: 1\nhosts: {storage: a, general: b, appliance: c}\nfacts: &anchor {}\n")]
    [InlineData("not: [a mapping")]
    public async Task An_invalid_declaration_is_refused_before_any_decision(string document)
    {
        // Act
        var run = await Run(document, "check", "--mode", "constrained");

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutStandardOutput();
        run.Error.ShouldStartWith("Invalid placement declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_declaration_file_is_refused_without_naming_its_path()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        var run = await InventoryCommandHarness.Invoke("placement", "check", "--site", Path.Join(directory.Path, "absent.yml"));

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Invalid placement declaration.\n");
    }
}
