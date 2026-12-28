using System.Text;
using SharedKernel.Results;

namespace SharedKernel.Secrets.Tests.Unit;

/// <summary>A repository with one encrypted document, a state directory, and fake programs.</summary>
internal sealed class RepositoryScenario : IDisposable
{
    /// <summary>A file that does not exist at first.</summary>
    public const string New = "secrets/new/export.sops.json";

    private readonly TemporaryDirectory _state = new();
    private readonly InvariantStringWriter _error = new();

    /// <summary>Creates the scenario with a program that only its owner can write.</summary>
    public RepositoryScenario()
    {
        File.WriteAllText(Program, string.Empty);
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Gets the files.</summary>
    public VerifiedDocumentScenario Files { get; init; } = VerifiedDocumentScenario.Exact();

    /// <summary>Gets the fake sops.</summary>
    public EncryptingSopsTool Sops { get; } = new();

    /// <summary>Gets the fake program.</summary>
    public AttachedToolRunner Runner { get; } = new(exitCode: 7);

    /// <summary>Gets the state directory, which does not exist at first.</summary>
    public string State => Path.Combine(IO.FilePaths.ResolveLinks(_state.Path), "state");

    /// <summary>Gets the receipt.</summary>
    public string Receipt => Path.Combine(State, "export.receipt");

    /// <summary>Gets the key of the receipts.</summary>
    public string Key => Path.Combine(State, ".receipt-key");

    /// <summary>Gets the program that a run starts.</summary>
    public string Program => Path.Combine(IO.FilePaths.ResolveLinks(_state.Path), "client");

    /// <summary>Gets the reported failure.</summary>
    public string Error => _error.ToString();

    private SecretsPrograms Programs => new()
    {
        Runner = Runner,
        ExecutableResolver = new ExecutableMap(),
        Age = static () => throw new NotSupportedException(),
        Sops = () => Sops,
    };

    /// <summary>Replaces a file with content.</summary>
    public async Task<Result<ReplaceOutcome>> Replace(string content, string file = New, bool apply = true, Func<ReplaceSettings, ReplaceSettings>? change = null, string? root = null)
    {
        ReplaceSettings settings = new()
        {
            File = file,
            Plaintext = Encoding.UTF8.GetBytes(content),
            StateDirectory = State,
            ReceiptName = "export.receipt",
            Apply = apply,
        };
        return await SopsDocumentReplacement.Replace(root ?? Files.Root, Programs, change?.Invoke(settings) ?? settings, TestContext.Current.CancellationToken);
    }

    /// <summary>Runs a program with the value <c>db.password</c>.</summary>
    public async Task<int> Run(Func<RunSettings, RunSettings>? change = null)
    {
        RunSettings settings = new()
        {
            Secret = VerifiedDocumentScenario.Document + "#db.password",
            IdentityPath = Files.PathOf("identity.txt"),
            VariableNames = ["CLIENT_KEY"],
            Program = Program,
            Arguments = ["--flag", "a b"],
        };
        return await new SecretsRepository(Files.Root, Programs).Run(change?.Invoke(settings) ?? settings, _error, TestContext.Current.CancellationToken);
    }

    /// <summary>Runs a program with the value that an input holds.</summary>
    public async Task<int> RunWithInput(RecordedInput input, Func<RunSettings, RunSettings>? change = null, CancellationToken? cancellationToken = null)
    {
        RunSettings settings = new()
        {
            OpenValue = input.Open,
            VariableNames = ["CLIENT_KEY"],
            Program = Program,
        };
        return await new SecretsRepository(Files.Root, Programs).Run(change?.Invoke(settings) ?? settings, _error, cancellationToken ?? TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _error.Dispose();
        _state.Dispose();
        Files.Dispose();
    }
}
