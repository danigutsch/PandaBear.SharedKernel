using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the default operators read credentials from the process environment and stop before any request when the reference is unset.</summary>
public sealed class DefaultOperatorTests
{
    [Theory]
    [InlineData("dhcp", "plan", DhcpFixture.Declaration)]
    [InlineData("admin-password", "apply", AdminPasswordFixture.Declaration)]
    public async Task An_unset_environment_reference_fails_before_any_request(string group, string verb, string declaration)
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "private-site.yml");
        await File.WriteAllTextAsync(path, declaration, TestContext.Current.CancellationToken);
        var root = new RootCommand { TechnitiumCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var exit = await root.Parse(["technitium", group, verb, "--site", path]).InvokeAsync(
            new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(2);
        output.ToString().ShouldBeEmpty();
        error.ToString().ShouldNotBeEmpty();
    }
}
