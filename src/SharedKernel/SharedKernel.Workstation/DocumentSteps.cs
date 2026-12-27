using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// The steps of a run that need a decrypted document. They exist before the first observation, so that a document that is not valid leaves the
/// host as it is. Disposal overwrites the decrypted text.
/// </summary>
internal sealed class DocumentSteps : IDisposable
{
    /// <summary>The name of the step of <c>privateFiles</c>.</summary>
    public const string PrivateFilesName = "private-files";

    /// <summary>The name of the step of <c>sshClient</c>.</summary>
    public const string SshClientName = "ssh-client";

    /// <summary>The name of the step of <c>authorizedKeys</c>.</summary>
    public const string AuthorizedKeysName = "authorized-keys";

    private readonly ConvergeDocuments _documents;
    private PrivateDocument? _privateDocument;

    private DocumentSteps(ConvergeDocuments documents) => _documents = documents;

    /// <summary>Gets the step of <c>privateFiles</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? PrivateFiles { get; private set; }

    /// <summary>Gets the step of <c>sshClient</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? SshClient { get; private set; }

    /// <summary>Gets the step of <c>authorizedKeys</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? AuthorizedKeys { get; private set; }

    /// <summary>Reads the documents of the declared sections of this host and creates their steps.</summary>
    /// <param name="converge">The run, which has the device and what reads the documents.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="host">The host.</param>
    /// <param name="apply">Whether the run changes the host and therefore needs the decrypted text.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The device is not named, or a document is missing, not valid, or for another device. No message quotes a document.</exception>
    public static async Task<DocumentSteps> Read(
        WorkstationConverge converge, WorkstationConfiguration configuration, WorkstationHost host, bool apply, CancellationToken cancellationToken)
    {
        var declared = ForHost(configuration, host);
        if (converge.ReadDocuments is not { } read || declared is { PrivateFiles: null, SshClient: null, AuthorizedKeys: null })
        {
            return new DocumentSteps(new ConvergeDocuments());
        }

        if (declared.AuthorizedKeys is not null && converge.Device is null)
        {
            throw new InvalidOperationException("The document of authorizedKeys is for one device. Name this one with --device.");
        }

        DocumentSteps steps = new(await read(declared, apply, cancellationToken).ConfigureAwait(false));
        try
        {
            if (apply)
            {
                steps.Parse(declared, configuration, host.RequireHome(), converge.Device);
            }
            else
            {
                steps.Leave(declared, configuration, host.RequireHome());
            }

            return steps;
        }
        catch
        {
            steps.Dispose();
            throw;
        }
    }

    /// <summary>Returns the steps of a plan that found a difference or could not look for one.</summary>
    /// <param name="report">The report of the plan.</param>
    public static string[] NotCompared(ConvergenceReport report) =>
    [
        .. report.Steps
            .Where(static step => step.Name is PrivateFilesName or SshClientName or AuthorizedKeysName && step.Observed.Kind == ObservationKind.Changes)
            .Select(static step => step.Name),
    ];

    /// <inheritdoc />
    public void Dispose()
    {
        _privateDocument?.Dispose();
        _documents.Dispose();
    }

    /// <summary>Returns the documents of the declared sections that this host has.</summary>
    private static DocumentsDeclaration ForHost(WorkstationConfiguration configuration, WorkstationHost host) => new(
        configuration.PrivateFiles is not null && (host.IsLinux || host.IsWindows) ? configuration.Documents?.PrivateFiles : null,
        configuration.SshClient is not null && !host.IsWindows ? configuration.Documents?.SshClient : null,
        configuration.AuthorizedKeys is not null && host.IsLinux ? configuration.Documents?.AuthorizedKeys : null);

    /// <summary>Creates the steps of an apply from the decrypted text.</summary>
    private void Parse(DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, string? device)
    {
        if (declared.PrivateFiles is not null)
        {
            _privateDocument = Parsed("privateFiles", _documents.PrivateFiles, PrivateDocument.Parse);
            PrivateFiles = new PrivateFilesStep(configuration.PrivateFiles!, _privateDocument, home, _documents.PrivateFiles!.Revision);
        }

        if (declared.SshClient is not null)
        {
            SshClient = new SshClientStep(configuration.SshClient!, Parsed("sshClient", _documents.SshClient, SshHost.ParseDocument), home);
        }

        if (declared.AuthorizedKeys is not null)
        {
            var keys = Parsed("authorizedKeys", _documents.AuthorizedKeys, InboundKeys.ParseDocument);
            AuthorizedKeys = keys.Device == device
                ? new AuthorizedKeysStep(configuration.AuthorizedKeys!, keys, device, home)
                : throw new InvalidOperationException("The document of authorizedKeys is for another device than --device names.");
        }
    }

    /// <summary>Creates the steps of a plan, which has no decrypted text.</summary>
    private void Leave(DocumentsDeclaration declared, WorkstationConfiguration configuration, string home)
    {
        if (declared.PrivateFiles is not null)
        {
            var revision = _documents.PrivateFiles?.Revision ?? throw new InvalidOperationException("The document of privateFiles was not read.");
            PrivateFiles = ConvergenceStep.From(PrivateFilesName, async cancellationToken =>
                await PrivateFilesStep.IsDelivered(configuration.PrivateFiles!, home, revision, cancellationToken).ConfigureAwait(false)
                    ? StepObservation.Satisfied()
                    : Uncompared());
        }

        SshClient = declared.SshClient is null ? null : ConvergenceStep.From(SshClientName, static _ => Task.FromResult(Uncompared()));
        AuthorizedKeys = declared.AuthorizedKeys is null ? null : ConvergenceStep.From(AuthorizedKeysName, static _ => Task.FromResult(Uncompared()));
    }

    private static StepObservation Uncompared() => StepObservation.Changes([new PlannedChange(
        "compare the host with the document, which a plan does not decrypt",
        ChangePrivilege.Unprivileged,
        static _ => throw new InvalidOperationException("A plan changes nothing."))]);

    private static T Parsed<T>(string section, ConvergeDocument? document, Func<ReadOnlySpan<byte>, T> parse)
    {
        var content = document?.Content ?? throw new InvalidOperationException($"The document of {section} was not decrypted.");
        string problem;
        try
        {
            return parse(content);
        }
        catch (InvalidOperationException exception)
        {
            // WHY: The parsers never quote the document in the message of this exception.
            problem = exception.Message;
        }

        throw new InvalidOperationException($"The document of {section} is not valid: {problem}");
    }
}
