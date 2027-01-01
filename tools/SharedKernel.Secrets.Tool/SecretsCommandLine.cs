using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>secrets</c> command tree from what the commands need from the outside world.</summary>
/// <param name="WorkingDirectory">The directory that a relative path and the default root resolve from.</param>
/// <param name="ExecutableResolver">Finds age, age-keygen, sops, and git in the absolute directories of <c>PATH</c>.</param>
/// <param name="Runner">Runs the programs.</param>
/// <param name="OpenStandardInput">Opens standard input, which <c>encrypt</c> reads the plaintext from and <c>run --value-stdin</c> the value.</param>
/// <param name="OpenStandardOutput">Opens standard output, which <c>decrypt</c> writes the plaintext to.</param>
/// <param name="GetEnvironmentVariable">Reads an environment variable: <c>SOPS_AGE_KEY_FILE</c>, a path, and for <c>edit</c> the editor, the temporary root, and the terminal variables.</param>
/// <param name="IsTerminal">Tells whether standard input and output are a terminal, which <c>edit</c> needs.</param>
/// <param name="IsInputTerminal">Tells whether standard input alone is a terminal, which <c>run --value-stdin</c> refuses.</param>
/// <param name="FileReadTimeout">The longest a file read may take before the file counts as not readable (a FIFO or device would block forever); five seconds by default.</param>
internal sealed record SecretsCommandLine(
    string WorkingDirectory,
    IExecutableResolver ExecutableResolver,
    IToolRunner Runner,
    Func<Stream> OpenStandardInput,
    Func<Stream> OpenStandardOutput,
    Func<string, string?> GetEnvironmentVariable,
    Func<bool> IsTerminal,
    Func<bool> IsInputTerminal,
    TimeSpan? FileReadTimeout = null)
{
    /// <summary>Creates the root command.</summary>
    public RootCommand Create()
    {
        var rootOption = new RootOption(WorkingDirectory);
        var forceOption = new Option<bool>("--force")
        {
            Description = "Make the change. Without it the command only previews.",
        };

        var identityOption = new FileOption("--identity", WorkingDirectory)
        {
            Description = "The age identity file. Defaults to the path in SOPS_AGE_KEY_FILE.",
        };

        var root = new RootCommand("Generates, checks, and restores age identities; encrypts, decrypts, and edits SOPS files; updates their recipients and rotates their data keys; and checks every encrypted file against the creation rules in .config/sharedkernel-secrets.json. Secrets travel on standard input and output only, except that run hands one value to a program in its environment.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(RepositoryInspectionCommands.Browse(rootOption, identityOption, this));
        root.Subcommands.Add(KeygenCommand.Create(forceOption, this));
        root.Subcommands.Add(IdentityCommands.Create(identityOption, forceOption, this));
        root.Subcommands.Add(EncryptCommand.Create(rootOption, forceOption, this));
        root.Subcommands.Add(DecryptCommand.Create(rootOption, identityOption, forceOption, this));
        root.Subcommands.Add(EditCommand.Create(rootOption, identityOption, this));
        root.Subcommands.Add(RecipientsCommands.Create(rootOption, identityOption, forceOption, this));
        root.Subcommands.Add(RotateCommand.Create(rootOption, identityOption, forceOption, this));
        var run = RunCommand.Create(rootOption, identityOption, this);
        root.Subcommands.Add(run);
        RunCommand.GuardHelp(root, run);
        root.Subcommands.Add(RepositoryInspectionCommands.Verify(rootOption, this));
        root.Subcommands.Add(RegistryCommands.Create(rootOption, identityOption, this));
        return root;
    }
}
