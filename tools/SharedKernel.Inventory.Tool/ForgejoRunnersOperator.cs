using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>
/// Operates the Actions runners of a Forgejo instance: <c>mint</c> a registration and hand its token to an owner-only file, <c>queue</c> to learn whether anything
/// is waiting or running before a runner is stopped, and <c>verify</c> that the declared runners offer the declared labels and are visible to the repositories they serve.
/// </summary>
internal sealed class ForgejoRunnersOperator(Func<HttpMessageHandler>? openTransport = null, Func<string, string?>? readSecret = null, Func<string>? hostName = null)
{
    private static readonly string[] CiMarkers = ["CI", "GITEA_ACTIONS", "GITHUB_ACTIONS"];
    private readonly ForgejoSession session = new(openTransport, readSecret);

    /// <summary>Registers <c>runners</c> with <c>mint</c>, <c>queue</c> and <c>verify</c> under <paramref name="parent"/>.</summary>
    public static void AddCommands(Command parent, ForgejoRunnersOperator? operation = null)
    {
        var worker = operation ?? new();
        var group = new Command("runners", "Mint runner registrations, ask whether jobs are waiting or running, and verify the declared runners.");
        group.Subcommands.Add(worker.MintCommand());
        group.Subcommands.Add(worker.QueueCommand());
        group.Subcommands.Add(worker.VerifyCommand());
        parent.Subcommands.Add(group);
    }

    private const string SiteDescription = "Private versioned Forgejo declaration with an API token reference, and a runners section for mint and verify.";

    private Command MintCommand()
    {
        var site = new SiteOption(SiteDescription);
        var owner = new Option<string>("--owner") { Required = true, Description = "The declared owner of the registration." };
        var name = new Option<string>("--name") { Required = true, Description = "The declared runner name." };
        var output = MintDestination.OutputOption("registration token");
        var store = MintDestination.StoreOption("registration token");
        var command = new Command("mint", "Delete the earlier row of the declared runner, register it again and write the token to the output file or the store. Not idempotent.") { site, owner, name, output, store };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("runners", static declared => declared.Runners is not null, declared => MintRole(declared, args.GetRequiredValue(owner), args.GetRequiredValue(name))),
            async (api, declared, token) => await Mint(args.InvocationConfiguration, api, declared.Runners!, args.GetRequiredValue(owner), args.GetRequiredValue(name), MintDestination.Read(args, output, store), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }

    // A runner for an organization needs only an organization owner; one for a user needs the temporary token that only a site administrator can create for another user.
    private static ForgejoRole MintRole(ForgejoSite declared, string owner, string name)
        => declared.Runners?.Registrations.FirstOrDefault(entry => string.Equals(entry.Owner, owner, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Name, name, StringComparison.Ordinal)) is { IsUser: false }
            ? ForgejoRole.Owner : ForgejoRole.SiteAdmin;

    private Command QueueCommand()
    {
        var site = new SiteOption(SiteDescription);
        var refuse = new Option<bool>("--refuse-if-busy") { Description = "Exit 1 while any job is waiting or running, so that a caller stops before it stops a runner." };
        var command = new Command("queue", "List the jobs waiting or running on the whole instance. Only reads; exits 0 unless --refuse-if-busy is given and a job exists, or the list cannot be read.") { site, refuse };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("queue", static _ => true, static _ => ForgejoRole.SiteAdmin),
            async (api, _, token) => await ForgejoRunnerQueue.Run(args.InvocationConfiguration.Output, new(api), args.GetValue(refuse), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }

    private Command VerifyCommand()
    {
        var site = new SiteOption(SiteDescription);
        var command = new Command("verify", "Require that each declared runner is registered once, offers exactly the declared labels and is visible to the repositories it serves. Only reads.") { site };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("runners", static declared => declared.Runners is not null, static _ => ForgejoRole.SiteAdmin),
            async (api, declared, token) => await ForgejoRunnerVerify.Run(args.InvocationConfiguration, new(api), declared.Runners!, token).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }

    private async Task<int> Mint(InvocationConfiguration io, ForgejoApi api, ForgejoRunnersDeclaration declaration, string owner, string name, MintDestination destination, CancellationToken ct)
    {
        var registration = declaration.Registrations.FirstOrDefault(entry => string.Equals(entry.Owner, owner, StringComparison.OrdinalIgnoreCase) && string.Equals(entry.Name, name, StringComparison.Ordinal));
        var refusal = registration is null ? "The declaration has no registration with that owner and name." : Refusal(declaration);
        refusal ??= destination.Problem ?? await destination.Preflight(ct).ConfigureAwait(false);
        if (refusal is not null)
        {
            await io.Error.WriteLineAsync(("REFUSING: " + refusal).AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        return await ForgejoRunnerMint.Run(io, api, registration!, destination, ct).ConfigureAwait(false);
    }

    // Re-registering disconnects the daemon, which would be running the very job that asks for it. Cheap and local: no request precedes it.
    private string? Refusal(ForgejoRunnersDeclaration declaration)
    {
        var host = (hostName ?? (static () => Environment.MachineName))().Split('.')[0];
        if (declaration.RefusedHosts.Contains(host, StringComparer.OrdinalIgnoreCase))
        {
            return $"this host is {host}, which runs the runner daemon. Re-registering kills the daemon that would run this job; mint from an operator machine.";
        }

        var read = readSecret ?? SiteCustody.Read;
        return CiMarkers.FirstOrDefault(marker => !string.IsNullOrEmpty(read(marker))) is { } found
            ? $"{found} is set, so this is a CI job. Re-registering kills the daemon that would run this job; mint from an operator machine." : null;
    }
}
