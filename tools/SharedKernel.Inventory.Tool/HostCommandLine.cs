using System.CommandLine;
using SharedKernel.CommandLine;
using System.Diagnostics;
using SharedKernel.Processes;
using Result = SharedKernel.Results.Result;

namespace SharedKernel.Inventory.Tool;

/// <summary>Exposes read-only planning, explicit application, and verified Ubuntu host bootstrap.</summary>
internal static class HostCommandLine
{
    /// <summary>Creates the commands for the controller's SSH entry point.</summary>
    public static Command Create(IExecutableResolver? executables = null, IProcessRunner? controller = null)
    {
        var site = new SiteOption("Versioned site YAML file.");
        var host = new Option<string>("--host") { Required = true, Description = "Host with an independently pinned management endpoint." };
        var aptLock = new Option<string>("--apt-lock") { Description = "Authenticated archive lock on the controller." };
        var aptDirectory = new Option<string>("--guest-archive-directory") { Description = "Guest directory containing the locked apt archives." };
        var plan = new Command("plan", "List required native package changes.") { site, host };
        var verify = new Command("verify", "Read the guest's account, package versions, daemon and Compose plugin.") { site, host };
        var apply = new Command("apply", "Install the required host runtime and independently verify it.") { site, host, aptLock, aptDirectory };
        var root = new Command("host", "Provision an Ubuntu service host over pinned SSH.") { plan, apply, verify };
        foreach (var command in root.Subcommands)
        {
            command.SetAction(async (parsed, token) => await Execute(parsed, ManagedHost.Open(parsed.GetRequiredValue(site), parsed.GetRequiredValue(host), token, executables, controller),
                command == apply ? parsed.GetValue(aptLock) : null, command == apply ? parsed.GetValue(aptDirectory) : null, token).ConfigureAwait(false));
        }

        return root;
    }

    private static async Task<int> Execute(ParseResult parsed, Task<Results.Result<ManagedHost>> session, string? aptLock, string? aptDirectory, CancellationToken token)
    {
        var opened = await session.ConfigureAwait(false);
        if (opened.TryGetError(out var invalid))
        {
            return InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, invalid);
        }

        using var host = opened.Value;
        var verb = parsed.CommandResult.Command.Name;
        var result = await Execute(host, verb, aptLock, aptDirectory, parsed.InvocationConfiguration.Output, token).ConfigureAwait(false);
        return result.TryGetError(out var error) ? InventoryCommandLine.Report(parsed.InvocationConfiguration.Error, error) : 0;
    }

    private static async Task<Result> Execute(ManagedHost host, string verb, string? aptLock, string? aptDirectory, TextWriter report, CancellationToken token)
    {
        var user = await host.Ssh.Run(Command("/usr/bin/id", "-un"), null, token).ConfigureAwait(false);
        if (user.ExitCode != 0 || user.StandardOutput.TrimEnd() != host.Host.Management!.Ssh.User)
        {
            return Result.Error("Pinned SSH login verification failed for the selected account.");
        }

        if (verb == "apply")
        {
            var applied = await HostPackages.Apply(host.Ssh, host.Administrative, aptLock, aptDirectory, token).ConfigureAwait(false);
            if (applied.IsFailure)
            {
                return applied;
            }
        }

        var packages = await HostPackages.Plan(host.Ssh, token).ConfigureAwait(false);
        if (packages.IsFailure)
        {
            return packages.ToResult();
        }

        foreach (var change in packages.Value)
        {
            await report.WriteLineAsync($"package {change.Kind} {change.Requirement}".AsMemory(), token).ConfigureAwait(false);
        }

        if (verb == "plan")
        {
            return Result.Ok();
        }

        if (packages.Value.Count != 0)
        {
            return Result.Conflict("The required guest runtime packages are missing.");
        }

        var server = await host.Administrative.Run(Command("/usr/bin/docker", "version", "--format", "{{.Server.Version}}"), null, token).ConfigureAwait(false);
        var compose = await host.Ssh.Run(Command("/usr/bin/docker", "compose", "version", "--short"), null, token).ConfigureAwait(false);
        if (server.ExitCode != 0 || compose.ExitCode != 0 || string.IsNullOrWhiteSpace(server.StandardOutput) || string.IsNullOrWhiteSpace(compose.StandardOutput))
        {
            return Result.Conflict("The Docker daemon and Compose plugin must both answer their native version queries.");
        }

        await report.WriteLineAsync($"Docker {server.StandardOutput.Trim()} and Compose {compose.StandardOutput.Trim()}".AsMemory(), token).ConfigureAwait(false);
        return Result.Ok();
    }

    /// <summary>Builds a native Linux command using single arguments.</summary>
    public static ProcessStartInfo Command(string name, params ReadOnlySpan<string> arguments)
    {
        var command = new ProcessStartInfo(name);
        foreach (var argument in arguments)
        {
            command.ArgumentList.Add(argument);
        }

        return command;
    }
}
