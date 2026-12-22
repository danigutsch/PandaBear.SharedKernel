using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Mints a fresh single-use set-password link for each named declared person, on demand, into an owner-only file. A link is never printed.</summary>
internal static class AuthentikLinksOperator
{
    /// <summary>Registers <c>links</c> under <paramref name="parent"/>.</summary>
    public static void AddCommand(Command parent, AuthentikSession session)
    {
        var site = new SiteOption(AuthentikPeopleCommandLine.SiteDescription);
        var people = new Option<string[]>("--person") { Required = true, AllowMultipleArgumentsPerToken = true, Description = "A declared username to mint a link for; repeat or list several." };
        var file = new Option<string>("--links-file") { Required = true, Description = "Where the links are written, readable only by their owner." };
        var command = new Command("links", "Mint fresh set-password links for the named declared people. Links are single-use and short-lived: mint them at handoff time.") { site, people, file };
        command.SetAction(async (args, ct) => await session.Run(args.InvocationConfiguration, args.GetRequiredValue(site), ("people", static declared => declared.People is not null, AuthentikRole.Delegate),
            async (api, declared, token) => await Mint(args.InvocationConfiguration, api, declared.People!, args.GetRequiredValue(people), args.GetRequiredValue(file), token).ConfigureAwait(false), ct).ConfigureAwait(false));
        parent.Subcommands.Add(command);
    }

    private static async Task<int> Mint(InvocationConfiguration io, AuthentikApi api, AuthentikPeopleDeclaration declaration, string[] named, string file, CancellationToken ct)
    {
        var output = io.Output;
        var names = named.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
        var unknown = names.Where(name => declaration.Members.All(person => person.Username != name)).ToArray();
        if (unknown.Length > 0)
        {
            await output.WriteLineAsync($"REFUSED not declared: {string.Join(", ", unknown)}".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var users = await AuthentikDirectory.Users(api, ct).ConfigureAwait(false);
        var live = users.ToDictionary(static account => account.Username, static account => account.Pk, StringComparer.Ordinal);
        var absent = names.Where(name => !live.ContainsKey(name)).ToArray();
        if (absent.Length > 0)
        {
            await output.WriteLineAsync($"REFUSED declared but not in Authentik, run apply first: {string.Join(", ", absent)}".AsMemory(), ct).ConfigureAwait(false);
            return ToolExitCodes.NoResult;
        }

        var links = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var name in names)
        {
            if (await AuthentikRecovery.Mint(api, live[name], ct).ConfigureAwait(false) is not { } link)
            {
                await io.Error.WriteLineAsync($"FAIL {name}: no set-password link, Authentik would not mint one (does the active brand have a recovery flow?)".AsMemory(), ct).ConfigureAwait(false);
                return 1;
            }

            links[name] = link;
        }

        return await AuthentikPasswordLinks.Write(io, file, links, declaration, ct).ConfigureAwait(false) ? 0 : 1;
    }
}
