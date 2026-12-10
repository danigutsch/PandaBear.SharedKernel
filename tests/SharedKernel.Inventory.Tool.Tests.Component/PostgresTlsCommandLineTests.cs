using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins the shape of the <c>postgres tls</c> command line: which options are required and that every command and option explains itself.</summary>
public sealed class PostgresTlsCommandLineTests
{
    [Theory]
    [InlineData("tls mint --site s.yml", "--output")]
    [InlineData("tls mint --output out", "--site")]
    [InlineData("tls verify --site s.yml", "--material")]
    [InlineData("tls verify --material in", "--site")]
    public void A_missing_required_option_is_a_parse_error_that_names_it(string line, string missing)
    {
        ArgumentNullException.ThrowIfNull(line);
        var root = new RootCommand { PostgresTlsCommandLine.Create() };

        var errors = root.Parse(["postgres", .. line.Split(' ')]).Errors.Select(static error => error.Message).ToArray();

        errors.ShouldHaveSingleItem().ShouldContain(missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("tls mint --site s.yml --output out", false)]
    [InlineData("tls mint --site s.yml --output out --rotate", true)]
    public void Rotation_is_off_unless_it_is_requested_and_complete_lines_parse(string line, bool rotate)
    {
        ArgumentNullException.ThrowIfNull(line);
        var root = new RootCommand { PostgresTlsCommandLine.Create() };
        var parsed = root.Parse(["postgres", .. line.Split(' ')]);

        var mint = root.Subcommands.ShouldHaveSingleItem().Subcommands.ShouldHaveSingleItem().Subcommands.Where(static command => command.Name == "mint").ShouldHaveSingleItem();

        parsed.Errors.ShouldBeEmpty();
        parsed.GetValue(mint.Options.OfType<Option<bool>>().ShouldHaveSingleItem()).ShouldBe(rotate);
    }

    [Fact]
    public void Every_command_and_option_has_a_description()
    {
        var postgres = PostgresTlsCommandLine.Create();
        var tls = postgres.Subcommands.ShouldHaveSingleItem();
        var all = new List<Command> { postgres, tls };
        all.AddRange(tls.Subcommands);

        all.Select(static command => command.Name).ToArray().ShouldBe(["postgres", "tls", "mint", "verify"]);
        all.Where(static command => string.IsNullOrWhiteSpace(command.Description)).ShouldBeEmpty();
        all.SelectMany(static command => command.Options).Where(static option => string.IsNullOrWhiteSpace(option.Description)).ShouldBeEmpty();
        tls.Subcommands.SelectMany(static command => command.Options).Select(static option => option.Name).Order().Distinct().ToArray()
            .ShouldBe(["--material", "--output", "--rotate", "--site"]);
    }
}
