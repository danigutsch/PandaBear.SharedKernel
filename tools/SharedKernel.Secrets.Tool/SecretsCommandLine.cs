using System.CommandLine;
using SharedKernel.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets.Age;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Secrets.Tool;

/// <summary>Builds the <c>secrets</c> command tree.</summary>
internal static class SecretsCommandLine
{
    private const string IdentityVariable = "SOPS_AGE_KEY_FILE";

    /// <summary>Creates the root command.</summary>
    /// <param name="environment">The working directory, program lookup, process runner, standard streams, and environment reader.</param>
    /// <exception cref="ArgumentNullException"><paramref name="environment"/> is <see langword="null"/>.</exception>
    public static RootCommand Create(SecretsEnvironment environment)
    {
        ArgumentNullException.ThrowIfNull(environment);

        var rootOption = new RootOption(environment.WorkingDirectory);
        var forceOption = new Option<bool>("--force")
        {
            Description = "Make the change. Without it the command only previews.",
        };

        var keygenOutput = new Option<string>("--output", "-o")
        {
            Description = "The identity file to create. It must not exist; age-keygen writes it with mode 0600.",
            HelpName = "path",
            Required = true,
        };
        var keygen = new Command("keygen", "Create an age identity file and print the public recipient. Previews unless --force is given.")
        {
            keygenOutput,
            forceOption,
        };
        keygen.SetAction(async (parseResult, cancellationToken) => await Repository(environment, environment.WorkingDirectory).CreateIdentity(
            new CreateIdentitySettings
            {
                IdentityPath = Path.GetFullPath(parseResult.GetValue(keygenOutput)!, environment.WorkingDirectory),
                Force = parseResult.GetValue(forceOption),
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));

        var encryptFile = new Argument<string>("file") { Description = "The new encrypted file, relative to the root, such as secrets/app.sops.yaml. A creation rule must match it." };
        var encrypt = new Command("encrypt", "Encrypt standard input to the recipients of the matching creation rule and create the file. Previews unless --force is given; never overwrites.")
        {
            encryptFile,
            rootOption,
            forceOption,
        };
        SetRootAction(encrypt, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.Encrypt(
            new EncryptSettings
            {
                File = parseResult.GetValue(encryptFile)!,
                Force = parseResult.GetValue(forceOption),
                OpenPlaintext = environment.OpenStandardInput,
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));

        var decryptTarget = new Argument<string>("target") { Description = "An encrypted file, or file#key.path for one value, relative to the root." };
        var identityOption = new Option<string>("--identity")
        {
            Description = "The age identity file. Defaults to the path in SOPS_AGE_KEY_FILE.",
            HelpName = "path",
        };
        var decryptOutput = new Option<string>("--output", "-o")
        {
            Description = "Write the plaintext to this new file inside the root (mode 0600, written through a temporary file) instead of standard output. Relative to the root, no symbolic links. Needs --force.",
            HelpName = "path",
        };
        var decrypt = new Command("decrypt", "Decrypt a file or one value to standard output. Writes to a file only with --output and --force.")
        {
            decryptTarget,
            rootOption,
            identityOption,
            decryptOutput,
            forceOption,
        };
        SetRootAction(decrypt, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var identity = await Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            return identity is null
                ? ToolExitCodes.NoResult
                : await repository.Decrypt(
                    new DecryptSettings
                    {
                        Target = parseResult.GetValue(decryptTarget)!,
                        IdentityPath = identity,
                        OutputPath = parseResult.GetValue(decryptOutput),
                        Force = parseResult.GetValue(forceOption),
                        OpenPlaintextOutput = environment.OpenStandardOutput,
                    },
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });

        var listFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var list = new Command("list", "Print the recipients that a file is encrypted to. Reads the file's metadata; decrypts nothing.")
        {
            listFile,
            rootOption,
        };
        SetRootAction(list, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.ListRecipients(
            parseResult.GetValue(listFile)!,
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));

        var checkFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var proveWith = new Option<string[]>("--prove-with-identity")
        {
            Description = "An identity file that must be able to decrypt the file. A trial decryption, run by sops in an empty directory with no configuration; the plaintext is discarded. Repeatable.",
            HelpName = "path",
            AllowMultipleArgumentsPerToken = false,
        };
        var proveAbsent = new Option<string[]>("--prove-absent-identity")
        {
            Description = "An identity file that must NOT be able to decrypt the file, such as a revoked key. Only meaningful next to a --prove-with-identity that decrypts. Repeatable.",
            HelpName = "path",
            AllowMultipleArgumentsPerToken = false,
        };
        var check = new Command("check", "Check that a file's labels are consistent with the recipients of its creation rule. Labels are not proof of who can decrypt; add --prove-with-identity for that.")
        {
            checkFile,
            rootOption,
            proveWith,
            proveAbsent,
        };
        SetRootAction(check, rootOption, environment, async (parseResult, repository, cancellationToken) => await repository.CheckRecipients(
            new CheckRecipientsSettings
            {
                File = parseResult.GetValue(checkFile)!,
                ProveWithIdentities = FullPaths(parseResult.GetValue(proveWith), environment),
                ProveAbsentIdentities = FullPaths(parseResult.GetValue(proveAbsent), environment),
            },
            parseResult.InvocationConfiguration.Output,
            parseResult.InvocationConfiguration.Error,
            cancellationToken).ConfigureAwait(false));

        var updateFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var update = new Command("update", "Make a file's recipients exactly those of its creation rule, keeping the data key (sops updatekeys). Change who can read a file by changing its rule, then run this. Previews unless --force is given.")
        {
            updateFile,
            rootOption,
            identityOption,
            forceOption,
        };
        SetRootAction(update, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var force = parseResult.GetValue(forceOption);
            var identity = force ? await Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false) : OptionalIdentity(parseResult, identityOption, environment);
            return force && identity is null
                ? ToolExitCodes.NoResult
                : await repository.UpdateRecipients(
                    new UpdateRecipientsSettings { File = parseResult.GetValue(updateFile)!, IdentityPath = identity, Force = force },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });

        var recipients = new Command("recipients", "Inspect, check, and update the recipients of encrypted files.")
        {
            list,
            check,
            update,
        };

        var rotateFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var rotate = new Command("rotate", "Encrypt a file again with a new data key for exactly the recipients of its creation rule (sops rotate), so a removed recipient's copy of the old key reads nothing new. Previews unless --force is given.")
        {
            rotateFile,
            rootOption,
            identityOption,
            forceOption,
        };
        SetRootAction(rotate, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var force = parseResult.GetValue(forceOption);
            var identity = force ? await Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false) : OptionalIdentity(parseResult, identityOption, environment);
            return force && identity is null
                ? ToolExitCodes.NoResult
                : await repository.Rotate(
                    new RotateSettings { File = parseResult.GetValue(rotateFile)!, IdentityPath = identity, Force = force },
                    parseResult.InvocationConfiguration.Output,
                    parseResult.InvocationConfiguration.Error,
                    cancellationToken).ConfigureAwait(false);
        });

        var editFile = new Argument<string>("file") { Description = "The encrypted YAML or JSON file, relative to the root." };
        var edit = new Command("edit", "Edit a file's decrypted document in VISUAL or EDITOR through sops edit, which keeps the data key. The plaintext exists only in a private directory under XDG_RUNTIME_DIR, or /dev/shm, which must be memory-backed, and is removed afterwards. Needs a terminal.")
        {
            editFile,
            rootOption,
            identityOption,
        };
        SetRootAction(edit, rootOption, environment, async (parseResult, repository, cancellationToken) =>
        {
            var error = parseResult.InvocationConfiguration.Error;
            if (!environment.IsTerminal())
            {
                await error.WriteLineAsync("edit needs a terminal for the editor. Without one, decrypt the file and encrypt it again instead.".AsMemory(), cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var editor = NonEmpty(environment.GetEnvironmentVariable("VISUAL")) ?? NonEmpty(environment.GetEnvironmentVariable("EDITOR"));
            if (editor is null)
            {
                await error.WriteLineAsync("No editor: set VISUAL or EDITOR.".AsMemory(), cancellationToken).ConfigureAwait(false);
                return ToolExitCodes.NoResult;
            }

            var identity = await Identity(parseResult, identityOption, environment, cancellationToken).ConfigureAwait(false);
            if (identity is null)
            {
                return ToolExitCodes.NoResult;
            }

            return await repository.Edit(
                BrowserEdit.Settings(environment, parseResult.GetValue(editFile)!, identity, editor),
                parseResult.InvocationConfiguration.Output,
                error,
                cancellationToken).ConfigureAwait(false);
        });

        var root = new RootCommand("Generates, checks, and restores age identities; encrypts, decrypts, and edits SOPS files; updates their recipients and rotates their data keys; and checks every encrypted file against the creation rules in .config/sharedkernel-secrets.json. Secrets travel on standard input and output only, except that run hands one value to a program in its environment.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(RepositoryInspectionCommands.Browse(rootOption, identityOption, environment));
        root.Subcommands.Add(keygen);
        root.Subcommands.Add(IdentityCommands.Create(identityOption, forceOption, environment));
        root.Subcommands.Add(encrypt);
        root.Subcommands.Add(decrypt);
        root.Subcommands.Add(edit);
        root.Subcommands.Add(recipients);
        root.Subcommands.Add(rotate);
        var run = RunCommand.Create(rootOption, identityOption, environment);
        root.Subcommands.Add(run);
        RunCommand.GuardHelp(root, run);
        root.Subcommands.Add(RepositoryInspectionCommands.Verify(rootOption, environment));
        return root;
    }

    /// <summary>
    /// Sets an action that runs with the repository at the existing <c>--root</c>, or prints that the root is not an
    /// existing directory and returns <see cref="ToolExitCodes.NoResult"/>.
    /// </summary>
    public static void SetRootAction(
        Command command,
        RootOption rootOption,
        SecretsEnvironment environment,
        Func<ParseResult, SecretsRepository, CancellationToken, Task<int>> action) =>
        command.SetAction(async (parseResult, cancellationToken) =>
            await OpenRepository(parseResult, rootOption, environment, cancellationToken).ConfigureAwait(false) is { } repository
                ? await action(parseResult, repository, cancellationToken).ConfigureAwait(false)
                : ToolExitCodes.NoResult);

    /// <summary>Returns the repository at the existing <c>--root</c>, or writes that the root is not an existing directory and returns <see langword="null"/>.</summary>
    public static async Task<SecretsRepository?> OpenRepository(ParseResult parseResult, RootOption rootOption, SecretsEnvironment environment, CancellationToken cancellationToken)
    {
        try
        {
            return Repository(environment, rootOption.GetExistingDirectory(parseResult));
        }
        catch (DirectoryNotFoundException exception)
        {
            await parseResult.InvocationConfiguration.Error.WriteLineAsync(exception.Message.AsMemory(), cancellationToken).ConfigureAwait(false);
            return null;
        }
    }

    private static SecretsRepository Repository(SecretsEnvironment environment, string root) => new(
        root,
        new SecretsPrograms
        {
            Runner = environment.Runner,
            ExecutableResolver = environment.ExecutableResolver,
            Age = () => ProcessAgeTool.Find(environment.Runner, environment.ExecutableResolver),
            Sops = () => ProcessSopsTool.Find(environment.Runner, environment.ExecutableResolver),
            FileReadTimeout = environment.FileReadTimeout ?? TimeSpan.FromSeconds(5),
        });

    // An empty path stays empty so that the engine refuses it, instead of resolving it to the working directory.
    private static string[] FullPaths(string[]? paths, SecretsEnvironment environment) =>
        [.. (paths ?? []).Select(path => path.Length > 0 ? Path.GetFullPath(path, environment.WorkingDirectory) : path)];

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Returns the absolute identity path from <c>--identity</c> or <c>SOPS_AGE_KEY_FILE</c>, or <see langword="null"/> when neither is given.</summary>
    /// <summary>Reads an explicit identity argument or the configured SOPS age identity path.</summary>
    public static string? OptionalIdentity(ParseResult parseResult, Option<string> identityOption, SecretsEnvironment environment)
    {
        var identity = parseResult.GetValue(identityOption) ?? environment.GetEnvironmentVariable(IdentityVariable);
        return string.IsNullOrEmpty(identity) ? null : Path.GetFullPath(identity, environment.WorkingDirectory);
    }

    /// <summary>Returns the absolute identity path from <c>--identity</c> or <c>SOPS_AGE_KEY_FILE</c>, or writes why there is none and returns <see langword="null"/>.</summary>
    public static async Task<string?> Identity(ParseResult parseResult, Option<string> identityOption, SecretsEnvironment environment, CancellationToken cancellationToken)
    {
        var identity = parseResult.GetValue(identityOption) ?? environment.GetEnvironmentVariable(IdentityVariable);
        if (!string.IsNullOrEmpty(identity))
        {
            return Path.GetFullPath(identity, environment.WorkingDirectory);
        }

        await parseResult.InvocationConfiguration.Error.WriteLineAsync(
            $"No identity file: pass --identity <path> or set {IdentityVariable} to the path of an identity file.".AsMemory(),
            cancellationToken).ConfigureAwait(false);
        return null;
    }
}
