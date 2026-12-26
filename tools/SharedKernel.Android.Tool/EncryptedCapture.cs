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
    private readonly Option<string> _state = PhoneOptions.State("the receipts of the captures");

    /// <summary>Adds the options to a command.</summary>
    public EncryptedCapture(Command command, string workingDirectory, PhoneHost host)
    {
        _workingDirectory = workingDirectory;
        _host = host;
        command.Options.Add(_secretsRoot);
        command.Options.Add(_rulesRoot);
        command.Options.Add(_state);
    }

    /// <summary>Compares or replaces the document and returns the exit code.</summary>
    /// <param name="parseResult">The parsed command line.</param>
    /// <param name="capture">The document, the content and the recipients. The directories of the command line are added.</param>
    /// <param name="output">Receives the outcome.</param>
    /// <param name="cancellationToken">Cancels the encryption.</param>
    /// <exception cref="InvalidOperationException">The document cannot be compared or replaced.</exception>
    public async Task<int> Store(ParseResult parseResult, ReplaceSettings capture, TextWriter output, CancellationToken cancellationToken)
    {
        var root = FilePaths.ResolveLinks(Path.GetFullPath(parseResult.GetValue(_secretsRoot)!, _workingDirectory));
        var outcome = await SopsDocumentReplacement.Replace(
            root,
            _host.Secrets,
            capture with
            {
                StateDirectory = Path.GetFullPath(parseResult.GetRequiredValue(_state), _workingDirectory),
                RulesRoot = PhoneOptions.FullPath(parseResult.GetValue(_rulesRoot), _workingDirectory),
            },
            cancellationToken).ConfigureAwait(false);
        if (outcome.IsFailure)
        {
            throw new InvalidOperationException(outcome.ErrorDetails.Detail);
        }

        var (message, exitCode) = outcome.Value switch
        {
            ReplaceOutcome.Unchanged => ("is current.", ToolExitCodes.Success),
            ReplaceOutcome.Replaced => ("was encrypted again.", ToolExitCodes.Success),
            _ => ("is missing or not current.", ToolExitCodes.Failed),
        };
        await PhoneCommandLine.WriteLines(output, $"{capture.File} {message}").ConfigureAwait(false);
        return exitCode;
    }
}
