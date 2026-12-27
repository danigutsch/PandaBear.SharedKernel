using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>
/// The steps of a run that need a decrypted document. They exist before the first observation, so that a document that is not valid leaves the
/// host as it is. Disposal overwrites the decrypted text of <c>privateFiles</c> and <c>gitCredentials</c>, the ones that a step keeps.
/// </summary>
internal sealed class DocumentSteps : IDisposable
{
    /// <summary>The name of the step of <c>privateFiles</c>.</summary>
    public const string PrivateFilesName = "private-files";

    /// <summary>The name of the step of <c>sshClient</c>.</summary>
    public const string SshClientName = "ssh-client";

    /// <summary>The name of the step of <c>authorizedKeys</c>.</summary>
    public const string AuthorizedKeysName = "authorized-keys";

    /// <summary>The name of the step of <c>gitCredentials</c>.</summary>
    public const string GitCredentialsName = "git-credentials";

    private PrivateDocument? _privateDocument;
    private PrivateDocument? _credentialDocument;

    private DocumentSteps(IConvergenceStep? privateFiles = null, IConvergenceStep? sshClient = null, IConvergenceStep? authorizedKeys = null, IConvergenceStep? gitCredentials = null)
    {
        PrivateFiles = privateFiles;
        SshClient = sshClient;
        AuthorizedKeys = authorizedKeys;
        GitCredentials = gitCredentials;
    }

    /// <summary>Gets the step of <c>privateFiles</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? PrivateFiles { get; private set; }

    /// <summary>Gets the step of <c>sshClient</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? SshClient { get; private set; }

    /// <summary>Gets the step of <c>authorizedKeys</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? AuthorizedKeys { get; private set; }

    /// <summary>Gets the step of <c>gitCredentials</c>, or <see langword="null"/> when it does not take part.</summary>
    public IConvergenceStep? GitCredentials { get; private set; }

    /// <summary>Reads the documents of the declared sections of this host and creates their steps.</summary>
    /// <param name="converge">The run, which has the device and what reads the documents.</param>
    /// <param name="configuration">The configuration.</param>
    /// <param name="host">The host.</param>
    /// <param name="apply">Whether the run changes the host and therefore needs the decrypted text.</param>
    /// <param name="credentials">The credentials of <c>sudo</c>, which it forgets before the program that decrypts starts.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <exception cref="InvalidOperationException">The device is not named, or a document is missing, not valid, or for another device. No message quotes a document. Or <c>sudo</c> does not forget its credentials.</exception>
    public static async Task<DocumentSteps> Read(
        WorkstationConverge converge, WorkstationConfiguration configuration, WorkstationHost host, bool apply, SudoCredentials credentials, CancellationToken cancellationToken)
    {
        var declared = ForHost(configuration, host);
        if (converge.ReadDocuments is not { } read || declared is { PrivateFiles: null, SshClient: null, AuthorizedKeys: null, GitCredentials: null })
        {
            return new DocumentSteps();
        }

        // WHY: The program that decrypts comes from PATH, and what an elevated process writes would belong to root.
        if (host.IsElevated)
        {
            return new DocumentSteps(Refused(PrivateFilesName), Refused(SshClientName), Refused(AuthorizedKeysName), Refused(GitCredentialsName));
        }

        if (declared.AuthorizedKeys is not null && converge.Device is null)
        {
            throw new InvalidOperationException("The document of authorizedKeys is for one device. Name this one with --device.");
        }

        if (apply)
        {
            // WHY: The credentials can be from before this run, and the account can replace the program that decrypts.
            credentials.ExpectOthers();
            await credentials.Require(cancellationToken).ConfigureAwait(false);
        }

        // WHY: The parsed steps need no bytes, so the decrypted text ends here and not after the last section.
        using var documents = await read(declared, apply, cancellationToken).ConfigureAwait(false);
        return Create(documents, declared, configuration, host.RequireHome(), apply, converge.Device);
    }

    /// <summary>Returns the steps of a plan that found a difference or could not look for one.</summary>
    /// <param name="report">The report of the plan.</param>
    public static string[] NotCompared(ConvergenceReport report) =>
    [
        .. report.Steps
            .Where(static step => step.Name is PrivateFilesName or SshClientName or AuthorizedKeysName or GitCredentialsName && step.Observed.Kind == ObservationKind.Changes)
            .Select(static step => step.Name),
    ];

    /// <inheritdoc />
    public void Dispose()
    {
        _privateDocument?.Dispose();
        _credentialDocument?.Dispose();
    }

    /// <summary>Returns the documents of the declared sections that this host has.</summary>
    private static DocumentsDeclaration ForHost(WorkstationConfiguration configuration, WorkstationHost host) => new(
        configuration.PrivateFiles is not null && (host.IsLinux || host.IsWindows) ? configuration.Documents?.PrivateFiles : null,
        configuration.SshClient is not null && !host.IsWindows ? configuration.Documents?.SshClient : null,
        configuration.AuthorizedKeys is not null && host.IsLinux ? configuration.Documents?.AuthorizedKeys : null,
        configuration.GitCredentials is not null && host.IsLinux ? configuration.Documents?.GitCredentials : null);

    private static DocumentSteps Create(
        ConvergeDocuments documents, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply, string? device)
    {
        DocumentSteps steps = new();
        try
        {
            if (apply)
            {
                steps.Parse(documents, declared, configuration, home, device);
            }
            else
            {
                steps.Leave(documents, declared, configuration, home);
            }

            return steps;
        }
        catch
        {
            steps.Dispose();
            throw;
        }
    }

    /// <summary>Creates the steps of an apply from the decrypted text.</summary>
    private void Parse(ConvergeDocuments documents, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, string? device)
    {
        if (declared.PrivateFiles is not null)
        {
            const string section = "privateFiles";
            _privateDocument = Parsed(section, documents.PrivateFiles, PrivateDocument.Parse);
            PrivateFilesStep step = new(configuration.PrivateFiles!, _privateDocument, home, documents.PrivateFiles!.Revision);
            Require(section, step.RequireValues);
            PrivateFiles = step;
        }

        if (declared.SshClient is not null)
        {
            SshClient = new SshClientStep(configuration.SshClient!, Parsed("sshClient", documents.SshClient, SshHost.ParseDocument), home);
        }

        if (declared.AuthorizedKeys is not null)
        {
            var keys = Parsed("authorizedKeys", documents.AuthorizedKeys, InboundKeys.ParseDocument);
            AuthorizedKeys = keys.Device == device
                ? new AuthorizedKeysStep(configuration.AuthorizedKeys!, keys, device, home)
                : throw new InvalidOperationException("The document of authorizedKeys is for another device than --device names.");
        }

        if (declared.GitCredentials is not null)
        {
            const string section = "gitCredentials";
            _credentialDocument = Parsed(section, documents.GitCredentials, PrivateDocument.Parse);
            GitCredentialsStep step = new(configuration.GitCredentials!, _credentialDocument, home, documents.GitCredentials!.Revision);
            Require(section, step.RequireValues);
            GitCredentials = step;
        }
    }

    /// <summary>Creates the steps of a plan, which has no decrypted text.</summary>
    private void Leave(ConvergeDocuments documents, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home)
    {
        if (declared.PrivateFiles is not null)
        {
            var revision = documents.PrivateFiles?.Revision ?? throw new InvalidOperationException("The document of privateFiles was not read.");
            PrivateFiles = ConvergenceStep.From(PrivateFilesName, async cancellationToken =>
                await PrivateFilesStep.IsDelivered(configuration.PrivateFiles!, home, revision, cancellationToken).ConfigureAwait(false)
                    ? StepObservation.Satisfied()
                    : Uncompared());
        }

        if (declared.GitCredentials is not null)
        {
            var revision = documents.GitCredentials?.Revision ?? throw new InvalidOperationException("The document of gitCredentials was not read.");
            GitCredentials = ConvergenceStep.From(GitCredentialsName, async cancellationToken =>
                await GitCredentialsStep.IsDelivered(configuration.GitCredentials!, home, revision, cancellationToken).ConfigureAwait(false)
                    ? StepObservation.Satisfied()
                    : Uncompared());
        }

        SshClient = declared.SshClient is null ? null : ConvergenceStep.From(SshClientName, static _ => Task.FromResult(Uncompared()));
        AuthorizedKeys = declared.AuthorizedKeys is null ? null : ConvergenceStep.From(AuthorizedKeysName, static _ => Task.FromResult(Uncompared()));
    }

    private static IConvergenceStep Refused(string name) => ConvergenceStep.From(name, static _ => Task.FromResult(
        StepObservation.Blocked("The section decrypts a document and writes files of your account. Run it without administrator rights.")));

    private static StepObservation Uncompared() => StepObservation.Changes([new PlannedChange(
        "compare the host with the document, which a plan does not decrypt",
        ChangePrivilege.Unprivileged,
        static _ => throw new InvalidOperationException("A plan changes nothing."))]);

    private static T Parsed<T>(string section, ConvergeDocument? document, Func<ReadOnlySpan<byte>, T> parse)
    {
        var content = document?.Content ?? throw new InvalidOperationException($"The document of {section} was not decrypted.");
        T? parsed = default;
        Require(section, () => parsed = parse(content));
        return parsed!;
    }

    /// <summary>Checks a document, and names its section when it is refused.</summary>
    private static void Require(string section, Action check)
    {
        string problem;
        try
        {
            check();
            return;
        }
        catch (InvalidOperationException exception)
        {
            // WHY: The parsers never quote the document in the message of this exception.
            problem = exception.Message;
        }

        throw new InvalidOperationException($"The document of {section} is not valid: {problem}");
    }
}
