using System.CommandLine;

namespace SharedKernel.Custody;

/// <summary>The two options that every command takes to read credentials and rosters from the site's encrypted store.</summary>
public sealed class CustodyOptions
{
    /// <summary>Gets the option that names the credentials document.</summary>
    internal Option<string> Credentials { get; } = new("--credentials")
    {
        Description = "Versioned YAML that maps each credential name a declaration references to an environment variable or a key of an encrypted file (optionally as of a revision). The document's directory is the store that the encrypted files and rosters are resolved under. A name that the environment sets keeps that value.",
        Recursive = true,
    };

    /// <summary>Gets the option that names the age identity.</summary>
    internal Option<string> Identity { get; } = new("--credentials-identity")
    {
        Description = "Local age identity file that decrypts the store's files. Needed only when a command references a value that is kept in an encrypted file.",
        Recursive = true,
    };

    /// <summary>Adds both options to the root and wraps every command so that its run reads from the store.</summary>
    /// <param name="root">The complete command tree.</param>
    /// <param name="tools">The programs that read the store.</param>
    /// <exception cref="ArgumentNullException"><paramref name="root"/> or <paramref name="tools"/> is <see langword="null"/>.</exception>
    public void Attach(Command root, SiteStoreTools tools)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(tools);
        root.Options.Add(Credentials);
        root.Options.Add(Identity);
        Wrap(root, tools);
    }

    private void Wrap(Command command, SiteStoreTools tools)
    {
        foreach (var child in command.Subcommands)
        {
            Wrap(child, tools);
        }

        if (command.Action is { } inner)
        {
            command.Action = new CustodyAction(this, tools, inner);
        }
    }
}
