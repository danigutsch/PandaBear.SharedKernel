using System.CommandLine;

namespace SharedKernel.CommandLine.Tests.Unit;

/// <summary>Tests the shared <c>--site</c> option and the verbs of a declared-state command group.</summary>
public sealed class DeclaredStateCommandTests
{
    [Fact]
    public void The_site_option_is_required()
    {
        // Arrange
        var option = new SiteOption("Declaration.");

        // Act
        var missing = CommandParsing.Parse([option]);
        var given = CommandParsing.Parse([option], "--site", "site.yml");

        // Assert
        option.Description.ShouldBe("Declaration.");
        missing.Errors.ShouldNotBeEmpty();
        given.GetValue(option).ShouldBe("site.yml");
    }

    [Fact]
    public async Task Each_verb_is_a_subcommand_that_runs_with_its_name_and_the_declaration()
    {
        // Arrange
        var group = new RootCommand("test");
        var runs = new List<(string Verb, string Site, bool Ack)>();
        var ack = new Option<bool>("--ack");
        DeclaredStateCommand.Add(group, "Declaration.", [new("plan", "Plan."), new("apply", "Apply.")],
            (parseResult, verb, site, _) =>
            {
                runs.Add((verb, site, parseResult.GetValue(ack)));
                return Task.FromResult(0);
            },
            (verb, command) =>
            {
                if (verb == "apply")
                {
                    command.Options.Add(ack);
                }
            });

        // Act
        var plan = await group.Parse(["plan", "--site", "a.yml"]).InvokeAsync(cancellationToken: TestContext.Current.CancellationToken);
        var apply = await group.Parse(["apply", "--site", "b.yml", "--ack"]).InvokeAsync(cancellationToken: TestContext.Current.CancellationToken);

        // Assert
        group.Subcommands.Select(static command => (command.Name, command.Description)).ShouldBe([("plan", "Plan."), ("apply", "Apply.")]);
        group.Subcommands[0].Options.OfType<SiteOption>().ShouldHaveSingleItem().Description.ShouldBe("Declaration.");
        group.Parse(["plan", "--site", "a.yml", "--ack"]).Errors.ShouldNotBeEmpty();
        (plan, apply).ShouldBe((0, 0));
        runs.ShouldBe([("plan", "a.yml", false), ("apply", "b.yml", true)]);
    }
}
