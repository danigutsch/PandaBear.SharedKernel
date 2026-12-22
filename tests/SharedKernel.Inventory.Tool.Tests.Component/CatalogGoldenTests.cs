namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that each generated page is exactly the golden file for two synthetic sites.</summary>
public sealed class CatalogGoldenTests
{
    [Theory]
    [InlineData("alpha", 0)]
    [InlineData("alpha", 1)]
    [InlineData("alpha", 2)]
    [InlineData("bravo", 0)]
    [InlineData("bravo", 1)]
    [InlineData("bravo", 2)]
    public async Task Each_page_is_the_golden_text(string name, int index)
    {
        // Arrange
        var site = SyntheticSites.Named(name);
        var (command, output) = GeneratorCommands.Catalogs[index];
        using var fixture = GeneratorFixture.For(site);

        // Act
        var run = await fixture.Run(command);

        // Assert
        run.ShouldNotLeakSecrets();
        run.Exit.ShouldBe(0, run.Transcript);
        run.Output.ShouldBe($"wrote {output}\n");
        GeneratorCommands.ShouldMatchGolden(fixture, site, output);
    }

    [Fact]
    public async Task A_second_render_changes_nothing()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);
        foreach (var (command, _) in GeneratorCommands.Catalogs)
        {
            var run = await fixture.Run(command);
            run.ShouldNotLeakSecrets();
        }

        var first = fixture.Snapshot();

        // Act
        foreach (var (command, _) in GeneratorCommands.Catalogs)
        {
            var again = await fixture.Run(command);
            again.ShouldNotLeakSecrets();
            again.Output.ShouldStartWith("unchanged", StringComparison.Ordinal);
        }

        // Assert
        fixture.Snapshot().ShouldBe(first);
    }

    [Fact]
    public async Task A_service_with_a_stack_on_the_standby_is_marked_and_a_disabled_fallback_or_absent_stack_is_not()
    {
        // Arrange
        var site = SyntheticSites.Named("alpha");
        using var fixture = GeneratorFixture.For(site);

        // Act
        var clientsRun = await fixture.Run("catalog", "clients");
        clientsRun.ShouldNotLeakSecrets();

        // Assert
        fixture.Read("docs/architecture/client-matrix.md").ShouldContain("| Files (OpenCloud) | TrueNAS + standby |", StringComparison.Ordinal);
        fixture.Read("docs/architecture/client-matrix.md").ShouldContain("| Photos (Immich) | TrueNAS |", StringComparison.Ordinal);

        fixture.Edit("inventory/group_vars/nas/client-catalog.yml", "app: opencloud", "app: fallback");
        var secondClientsRun = await fixture.Run("catalog", "clients");
        secondClientsRun.ShouldNotLeakSecrets();

        fixture.Read("docs/architecture/client-matrix.md").ShouldContain("| Files (OpenCloud) | TrueNAS |", StringComparison.Ordinal);
    }
}
