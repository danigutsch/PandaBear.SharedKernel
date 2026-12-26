using System.CommandLine;
using SharedKernel.IO;
using SharedKernel.Processes;
using SharedKernel.Secrets;

namespace SharedKernel.Android.Tool;

/// <summary>Stores a capture in the encrypted document of a repository.</summary>
internal sealed class EncryptedCapture
{
    private readonly string _workingDirectory;
    private readonly PhoneHost _host;
    private readonly Option<string?> _secretsRoot = PhoneOptions.SecretsRoot(isRequired: true);
    private readonly Option<string?> _rulesRoot = PhoneOptions.RulesRoot();
    private readonly Option<bool> _rulesFromSecretsRoot = new("--rules-from-secrets-root") { Description = "Take the creation rules from --secrets-root. Whoever can change that repository can then add a recipient of the next capture." };
    private readonly Option<string> _state = PhoneOptions.State("the receipts of the captures");

    /// <summary>Adds the options to a command.</summary>
    public EncryptedCapture(Command command, bool isApply, string workingDirectory, PhoneHost host)
    {
        _workingDirectory = workingDirectory;
        _host = host;
        command.Options.Add(_secretsRoot);
        command.Options.Add(_rulesRoot);
        command.Options.Add(_state);
        if (!isApply)
        {
            return;
        }

        // WHY: An unattended apply encrypts new content, so taking its recipients from the repository that it writes to must be a decision.
        command.Options.Add(_rulesFromSecretsRoot);
        command.Validators.Add(result =>
        {
            if (result.GetValue(_rulesRoot) is not null == result.GetValue(_rulesFromSecretsRoot))
            {
                result.AddError("Pass either --rules-root with a reviewed checkout, or --rules-from-secrets-root.");
            }
        });
    }

    /// <summary>Compares or replaces the document and returns the exit code.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="capture">The document, the content and the recipients. The directories of the command line are added.</param>
    /// <param name="output">Receives the outcome.</param>
    /// <param name="cancellationToken">Cancels the encryption.</param>
    /// <exception cref="InvalidOperationException">The document cannot be compared or replaced.</exception>
    public async Task<int> Store(ParseResult parseResult, ReplaceSettings capture, TextWriter output, CancellationToken cancellationToken)
    {
        var (message, exitCode) = await Replace(parseResult, capture, cancellationToken).ConfigureAwait(false) switch
        {
            ReplaceOutcome.Unchanged => ("is current.", ToolExitCodes.Success),
            ReplaceOutcome.Replaced => ("was encrypted again.", ToolExitCodes.Success),
            _ => ("is missing or not current.", ToolExitCodes.Failed),
        };
        await PhoneCommandLine.WriteLines(output, $"{capture.File} {message}").ConfigureAwait(false);
        return exitCode;
    }

    /// <summary>Reports whether an existing document holds, as far as the receipts prove, another content.</summary>
    /// <exception cref="InvalidOperationException">The document cannot be compared.</exception>
    public async Task<bool> WouldReplace(ParseResult parseResult, ReplaceSettings capture, CancellationToken cancellationToken) =>
        Path.Exists(Path.Join(Root(parseResult), capture.File))
        && await Replace(parseResult, capture with { Apply = false }, cancellationToken).ConfigureAwait(false) == ReplaceOutcome.Pending;

    private string Root(ParseResult parseResult) => FilePaths.ResolveLinks(Path.GetFullPath(parseResult.GetValue(_secretsRoot)!, _workingDirectory));

    private async Task<ReplaceOutcome> Replace(ParseResult parseResult, ReplaceSettings capture, CancellationToken cancellationToken)
    {
        var outcome = await SopsDocumentReplacement.Replace(
            Root(parseResult),
            _host.Secrets,
            capture with
            {
                StateDirectory = Path.GetFullPath(parseResult.GetRequiredValue(_state), _workingDirectory),
                RulesRoot = PhoneOptions.FullPath(parseResult.GetValue(_rulesRoot), _workingDirectory),
            },
            cancellationToken).ConfigureAwait(false);
        return outcome.IsSuccess ? outcome.Value : throw new InvalidOperationException(outcome.ErrorDetails.Detail);
    }
}
