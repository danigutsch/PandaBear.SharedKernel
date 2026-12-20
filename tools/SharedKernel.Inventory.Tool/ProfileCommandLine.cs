using System.CommandLine;
using SharedKernel.CommandLine;

namespace SharedKernel.Inventory.Tool;

/// <summary>Builds the <c>profile</c> commands that render one person's client configuration. A profile carries no password and no token.</summary>
internal static class ProfileCommandLine
{
    /// <summary>Creates <c>profile dav</c> and <c>profile bookmarks</c>.</summary>
    public static Command Create()
    {
        var root = new Command("profile", "Render one declared person's client configuration with no password or token in it.");
        root.Subcommands.Add(Leaf("dav", "Render an Apple configuration profile with a calendar and a contacts account. The device asks for the password when the profile is installed.", GeneratorJobs.Dav));
        root.Subcommands.Add(Leaf("bookmarks", "Render a bookmark-sync account import for a WebDAV target, with an explicitly empty password and passphrase.", GeneratorJobs.Bookmarks));
        return root;
    }

    private static Command Leaf(string name, string description, Func<GeneratorSite, string, CancellationToken, Task<GeneratedFile>> build)
    {
        var site = new SiteOption("Private versioned declaration with a people section, a domain and the profile section.");
        var person = new Option<string>("--person") { Required = true, Description = "User name of a declared member of the profile's group." };
        var check = new Option<bool>("--check") { Description = "Fail when the file on disk differs from a fresh render. Writes nothing." };
        var command = new Command(name, description) { site, person, check };
        command.SetAction(async (parsed, ct) => await GeneratorOperator.Run(parsed.InvocationConfiguration, parsed.GetRequiredValue(site), parsed.GetValue(check), async declared => await build(declared, parsed.GetRequiredValue(person), ct).ConfigureAwait(false), ct).ConfigureAwait(false));
        return command;
    }
}
