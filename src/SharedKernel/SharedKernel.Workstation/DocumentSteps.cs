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

    private readonly HashSet<string> _uncompared = [];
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
    /// <param name="apply">Whether the run changes the host and therefore needs the content of every document.</param>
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

    /// <summary>Returns the steps of a plan that had no content and whose last delivery was not the same version of the document.</summary>
    /// <param name="report">The report of the plan.</param>
    public string[] NotCompared(ConvergenceReport report) =>
    [
        .. report.Steps
            .Where(step => _uncompared.Contains(step.Name) && step.Observed.Kind == ObservationKind.Changes)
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
        configuration.PrivateFiles is not null ? configuration.Documents?.PrivateFiles : null,
        configuration.SshClient is not null && !host.IsWindows ? configuration.Documents?.SshClient : null,
        configuration.AuthorizedKeys is not null && host.IsLinux ? configuration.Documents?.AuthorizedKeys : null,
        configuration.GitCredentials is not null && host.IsLinux ? configuration.Documents?.GitCredentials : null);

    private static DocumentSteps Create(
        ConvergeDocuments documents, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply, string? device)
    {
        DocumentSteps steps = new();
        try
        {
            steps.CreatePrivateFiles(documents.PrivateFiles, declared, configuration, home, apply);
            steps.CreateSshClient(documents.SshClient, declared, configuration, home, apply);
            steps.CreateAuthorizedKeys(documents.AuthorizedKeys, declared, configuration, home, apply, device);
            steps.CreateGitCredentials(documents.GitCredentials, declared, configuration, home, apply);
            return steps;
        }
        catch
        {
            steps.Dispose();
            throw;
        }
    }

    private void CreatePrivateFiles(ConvergeDocument? document, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply)
    {
        const string section = "privateFiles";
        if (declared.PrivateFiles is null)
        {
            return;
        }

        var revision = Revision(section, document);
        if (IsUncompared(document, apply))
        {
            PrivateFiles = Leave(PrivateFilesName, async cancellationToken =>
                await PrivateFilesStep.IsDelivered(configuration.PrivateFiles!, home, revision, cancellationToken).ConfigureAwait(false));
            return;
        }

        _privateDocument = Parsed(section, document, PrivateDocument.Parse);
        PrivateFilesStep step = new(configuration.PrivateFiles!, _privateDocument, home, revision);
        Require(section, step.RequireValues);
        PrivateFiles = step;
    }

    private void CreateSshClient(ConvergeDocument? document, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply)
    {
        if (declared.SshClient is not null)
        {
            SshClient = IsUncompared(document, apply)
                ? Leave(SshClientName, static _ => Task.FromResult(false))
                : new SshClientStep(configuration.SshClient!, Parsed("sshClient", document, SshHost.ParseDocument), home);
        }
    }

    private void CreateAuthorizedKeys(
        ConvergeDocument? document, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply, string? device)
    {
        if (declared.AuthorizedKeys is null)
        {
            return;
        }

        if (IsUncompared(document, apply))
        {
            AuthorizedKeys = Leave(AuthorizedKeysName, static _ => Task.FromResult(false));
            return;
        }

        var keys = Parsed("authorizedKeys", document, InboundKeys.ParseDocument);
        AuthorizedKeys = keys.Device == device
            ? new AuthorizedKeysStep(configuration.AuthorizedKeys!, keys, device, home)
            : throw new InvalidOperationException("The document of authorizedKeys is for another device than --device names.");
    }

    private void CreateGitCredentials(ConvergeDocument? document, DocumentsDeclaration declared, WorkstationConfiguration configuration, string home, bool apply)
    {
        const string section = "gitCredentials";
        if (declared.GitCredentials is null)
        {
            return;
        }

        var revision = Revision(section, document);
        if (IsUncompared(document, apply))
        {
            GitCredentials = Leave(GitCredentialsName, async cancellationToken =>
                await GitCredentialsStep.IsDelivered(configuration.GitCredentials!, home, revision, cancellationToken).ConfigureAwait(false));
            return;
        }

        _credentialDocument = Parsed(section, document, PrivateDocument.Parse);
        GitCredentialsStep step = new(configuration.GitCredentials!, _credentialDocument, home, revision)
        {
            ExpectedHelpers = apply ? [] : [.. (configuration.HomeFiles?.Git?.Credentials ?? []).Select(static credential => credential.Address)],
        };
        Require(section, step.RequireValues);
        GitCredentials = step;
    }

    private static bool IsUncompared(ConvergeDocument? document, bool apply) => !apply && document?.Content is null;

    private static string Revision(string section, ConvergeDocument? document) =>
        document?.Revision ?? throw new InvalidOperationException($"The document of {section} was not read.");

    /// <summary>Creates the step of a plan without the content, which knows at most whether the last delivery had the same version.</summary>
    private IConvergenceStep Leave(string name, Func<CancellationToken, Task<bool>> isDelivered)
    {
        _uncompared.Add(name);
        return ConvergenceStep.From(name, async cancellationToken =>
            await isDelivered(cancellationToken).ConfigureAwait(false) ? StepObservation.Satisfied() : Uncompared());
    }

    private static IConvergenceStep Refused(string name) => ConvergenceStep.From(name, static _ => Task.FromResult(
        StepObservation.Blocked("The section reads a private document and writes files of your account. Run it without administrator rights.")));

    private static StepObservation Uncompared() => StepObservation.Changes([new PlannedChange(
        "compare the host with the document, which a plan does not decrypt",
        ChangePrivilege.Unprivileged,
        static _ => throw new InvalidOperationException("A plan changes nothing."))]);

    private static T Parsed<T>(string section, ConvergeDocument? document, Func<ReadOnlySpan<byte>, T> parse)
    {
        var content = document?.Content ?? throw new InvalidOperationException($"The document of {section} was not read.");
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
