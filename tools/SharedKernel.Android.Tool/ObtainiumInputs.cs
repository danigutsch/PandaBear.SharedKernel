using System.CommandLine;
using System.Security.Cryptography;
using SharedKernel.CommandLine;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tool;

namespace SharedKernel.Android.Tool;

/// <summary>The options that name a declaration and an export: two files, or the encrypted documents of a repository.</summary>
internal sealed class ObtainiumInputs
{
    private readonly string _workingDirectory;
    private readonly PhoneHost _host;
    private readonly RootOption _root;
    private readonly Option<string> _kind = new("--kind") { Description = "import: a file that Obtainium imports. links: links that Obtainium opens, also for apps that the phone does not know yet.", Required = true };
    private readonly FileOption _declaration;
    private readonly FileOption _export;
    private readonly Option<string?> _secretsRoot;
    private readonly FileOption _identity;
    private readonly Option<string?> _rulesRoot;

    /// <summary>Adds the options to a command.</summary>
    public ObtainiumInputs(Command command, string workingDirectory, PhoneHost host)
    {
        _workingDirectory = workingDirectory;
        _host = host;
        _root = new RootOption(workingDirectory);
        _declaration = new FileOption("--declaration", workingDirectory) { AcceptsStandardInput = true, Description = "The app declaration as plain JSON.", HelpName = "file" };
        _export = new FileOption("--export", workingDirectory) { AcceptsStandardInput = true, Description = "The export of the phone as plain JSON, or - for standard input.", HelpName = "file" };
        _identity = new FileOption("--identity", workingDirectory) { Description = "The age identity file that decrypts the documents of --secrets-root." };
        _secretsRoot = PhoneOptions.SecretsRoot(workingDirectory, isRequired: false);
        _rulesRoot = PhoneOptions.RulesRoot(workingDirectory);
        _kind.AcceptOnlyFromAmong("import", "links");
        foreach (var option in (Option[])[_root, _kind, _declaration, _export, _secretsRoot, _identity, _rulesRoot])
        {
            command.Options.Add(option);
        }

        command.Validators.Add(result =>
        {
            var hasFiles = result.GetResult(_declaration) is not null && result.GetResult(_export) is not null;
            var hasDocuments = result.GetResult(_secretsRoot) is not null && result.GetResult(_identity) is not null;
            var hasOther = hasFiles
                ? result.GetResult(_secretsRoot) is not null || result.GetResult(_identity) is not null || result.GetResult(_rulesRoot) is not null
                : result.GetResult(_declaration) is not null || result.GetResult(_export) is not null;
            if (hasFiles == hasDocuments || hasOther)
            {
                result.AddError("Pass either --declaration with --export, or --secrets-root with --identity.");
            }
        });
    }

    /// <summary>Reports whether the command works with links.</summary>
    public bool IsLinks(ParseResult parseResult) => parseResult.GetRequiredValue(_kind) == "links";

    /// <summary>Reports whether the inputs are encrypted, so that comparing them needs an identity.</summary>
    public bool IsEncrypted(ParseResult parseResult) => parseResult.GetValue(_secretsRoot) is not null;

    /// <summary>Says that a plan leaves encrypted inputs alone, and returns the exit code for a result that is not current.</summary>
    public static async Task<int> ReportNotCompared(TextWriter output)
    {
        await PhoneCommandLine.WriteLines(output, "Not compared: the inputs are encrypted, and a plan decrypts nothing. The apply command compares them.").ConfigureAwait(false);
        return ToolExitCodes.Failed;
    }

    /// <summary>Reads the configuration.</summary>
    public async Task<PhoneConfiguration> Configuration(ParseResult parseResult, CancellationToken cancellationToken) =>
        await PhoneConfiguration.Read(_root.GetExistingDirectory(parseResult), cancellationToken).ConfigureAwait(false);

    /// <summary>Renders the file from the inputs. The caller overwrites the content after use.</summary>
    /// <exception cref="InvalidOperationException">An input is invalid.</exception>
    public async Task<(byte[] Content, int UndiscoveredCount)> Render(ParseResult parseResult, CancellationToken cancellationToken)
    {
        var configuration = await Configuration(parseResult, cancellationToken).ConfigureAwait(false);
        var settings = configuration.Obtainium;
        var isPlain = !IsEncrypted(parseResult);
        using var declaration = isPlain
            ? await ReadPlain(parseResult.GetValue(_declaration)!, cancellationToken).ConfigureAwait(false)
            : await Decrypt(parseResult, settings, settings.DeclarationDocument, "declarationDocument", cancellationToken).ConfigureAwait(false);
        using var export = isPlain
            ? await ReadPlain(parseResult.GetValue(_export)!, cancellationToken).ConfigureAwait(false)
            : await Decrypt(parseResult, settings, settings.ExportDocument, "exportDocument", cancellationToken).ConfigureAwait(false);
        var import = ObtainiumImport.Create(declaration.AsSpan(), export.AsSpan());
        return (IsLinks(parseResult) ? import.ToLinkFile(settings.LinkLimit) : import.ToImportFile(), import.UndiscoveredCount);
    }

    /// <summary>Refuses an output that would replace an input or lie between the encrypted documents.</summary>
    /// <exception cref="InvalidOperationException">The output is in the wrong place.</exception>
    public void CheckOutput(ParseResult parseResult, string output)
    {
        var target = FilePaths.ResolveLinks(output);
        if (parseResult.GetValue(_secretsRoot) is { } root)
        {
            var parent = Path.TrimEndingDirectorySeparator(FilePaths.ResolveLinks(root)) + Path.DirectorySeparatorChar;
            if (target.StartsWith(parent, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The output holds plain text, so it must not be inside --secrets-root.");
            }
        }

        if (((string?[])[parseResult.GetValue(_declaration), parseResult.GetValue(_export), parseResult.GetValue(_identity)])
            .Any(input => input is not (null or "-") && FilePaths.MayNameSameFile(input, output)))
        {
            throw new InvalidOperationException("The output is one of the inputs.");
        }
    }

    private async Task<SecretBytes> ReadPlain(string path, CancellationToken cancellationToken)
    {
        var content = await PhoneCommandLine.ReadInput(path, _workingDirectory, _host, ObtainiumImport.MaxBytes, cancellationToken).ConfigureAwait(false);
        var kept = SecretBytes.CopyOf(content);
        CryptographicOperations.ZeroMemory(content);
        return kept;
    }

    private async Task<SecretBytes> Decrypt(ParseResult parseResult, ObtainiumSettings settings, string? document, string name, CancellationToken cancellationToken)
    {
        var file = EncryptedFilePath.Create(document ?? throw new InvalidOperationException($"{PhoneConfiguration.RelativePath}: $.obtainium.{name} is required with --secrets-root."));
        var identity = AgeIdentityRef.Create(parseResult.GetValue(_identity));
        if (file.IsFailure || identity.IsFailure)
        {
            throw new InvalidOperationException((file.ErrorDetails ?? identity.ErrorDetails)!.Detail);
        }

        var root = FilePaths.ResolveLinks(parseResult.GetValue(_secretsRoot)!);
        var rules = await SecretsConfigurationFile.Read(parseResult.GetValue(_rulesRoot) ?? root, cancellationToken).ConfigureAwait(false);
        if (settings.ExactRecipients is { } count && rules.FirstMatch(file.Value)?.Recipients.Count != count)
        {
            throw new InvalidOperationException($"The creation rule of $.obtainium.{name} does not have the required number of recipients.");
        }

        var verified = await VerifiedSopsDocument.Read(root, file.Value, rules, VerifiedSopsDocument.MaxBytes, cancellationToken).ConfigureAwait(false);
        if (verified.IsFailure)
        {
            throw new InvalidOperationException(verified.ErrorDetails.Detail);
        }

        var decrypted = await verified.Value.Decrypt(_host.Secrets.Sops(), identity.Value, cancellationToken).ConfigureAwait(false);
        return decrypted.IsSuccess ? decrypted.Value : throw new InvalidOperationException(decrypted.ErrorDetails.Detail);
    }
}
