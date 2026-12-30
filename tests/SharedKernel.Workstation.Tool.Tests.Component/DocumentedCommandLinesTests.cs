using System.CommandLine.Help;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Tests that the tool README documents only command lines and a configuration that the tool accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "DocumentedCommandLines")]
public sealed class DocumentedCommandLinesTests
{
    [Fact]
    public void Every_readme_command_line_parses_to_a_tool_command()
    {
        // Arrange
        var root = WorkstationCommandLine.Create(Path.GetTempPath(), ToolHost.Current());
        var commandLines = ToolReadme.CommandLines();

        // Act
        var failures = commandLines
            .Select(commandLine => (CommandLine: commandLine, Result: root.Parse(ToolReadme.Arguments(commandLine))))
            .Where(static entry => entry.Result.Errors.Count > 0
                || (entry.Result.Action is not HelpAction && !ReferenceEquals(entry.Result.Action, entry.Result.CommandResult.Command.Action)))
            .Select(static entry => entry.CommandLine + " => " + string.Join("; ", entry.Result.Errors.Select(static error => error.Message)))
            .ToArray();

        // Assert
        commandLines.ShouldNotBeEmpty();
        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_configuration_of_the_readme_is_valid()
    {
        // Arrange
        using TemporaryDirectory root = new();
        var example = ToolReadme.Read().Split("```json\n")[1].Split("```")[0];
        Directory.CreateDirectory(Path.Combine(root.Path, ".config"));
        await File.WriteAllTextAsync(Path.Combine(root.Path, WorkstationConfiguration.RelativePath), example, TestContext.Current.CancellationToken);

        // Act
        var configuration = await WorkstationConfiguration.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        configuration.UserUnits.ShouldNotBeNull();
        configuration.AcPower.ShouldNotBeNull();
        configuration.HyperVFirewall.ShouldNotBeNull();
        configuration.LoopbackOrder.ShouldNotBeNull();
        configuration.DynamicPorts.ShouldNotBeNull();
        configuration.Tailscale.ShouldNotBeNull();
        configuration.Fonts.ShouldNotBeNull();
        configuration.WslBoot.ShouldNotBeNull();
        configuration.Ufw.ShouldNotBeNull();
        configuration.LanRoute.ShouldNotBeNull();
        configuration.LibvirtNetworks.ShouldNotBeNull();
        configuration.PodmanPrune.ShouldNotBeNull();
        configuration.GitHubCliBridge.ShouldNotBeNull();
        configuration.HomeFiles.ShouldNotBeNull();
        configuration.PrivateFiles.ShouldNotBeNull();
        configuration.SshClient.ShouldNotBeNull();
        configuration.AuthorizedKeys.ShouldNotBeNull();
        configuration.SshListener.ShouldNotBeNull();
        configuration.Dconf.ShouldNotBeNull();
        configuration.Account.ShouldNotBeNull();
        configuration.SystemdDropIns.ShouldNotBeNull();
        configuration.MarkerFiles.ShouldNotBeNull();
        configuration.CpuPackages.ShouldNotBeNull();
        configuration.Documents.ShouldNotBeNull();
        configuration.GuestVm.ShouldNotBeNull();
    }
}
