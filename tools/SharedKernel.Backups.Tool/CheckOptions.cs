using System.CommandLine;
using SharedKernel.Backups.Restic;

namespace SharedKernel.Backups.Tool;

/// <summary>The options <c>--verbose</c> and <c>--local-env</c>, which the checks share.</summary>
internal sealed class CheckOptions
{
    private readonly Option<bool> _verbose = new("--verbose", "-v")
    {
        Description = "Also print where the credentials of each repository came from, the paths of its snapshot, and why a machine is dormant.",
    };

    private readonly Option<bool> _localEnvironment = new("--local-env")
    {
        Description = "Use only the credential files of this machine and never the vault. Only with --fleet.",
    };

    /// <summary>Adds the options to a command.</summary>
    /// <param name="command">The command.</param>
    /// <param name="fleet">The option that chooses the fleet.</param>
    public CheckOptions(Command command, Option<bool> fleet)
    {
        command.Options.Add(_verbose);
        command.Options.Add(_localEnvironment);
        command.Validators.Add(result =>
        {
            if (result.GetValue(_localEnvironment) && !result.GetValue(fleet))
            {
                result.AddError("--local-env needs --fleet.");
            }
        });
    }

    /// <summary>Returns what a command line asks for.</summary>
    public BackupCheckOptions Read(ParseResult parseResult) => new()
    {
        IncludesDetails = parseResult.GetValue(_verbose),
        UsesOnlyCredentialFiles = parseResult.GetValue(_localEnvironment),
    };
}
