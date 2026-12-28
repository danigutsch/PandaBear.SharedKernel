using System.Globalization;
using System.Text;

namespace SharedKernel.Secrets.Tool.Tests.Component;

/// <summary>
/// A repository with <see cref="File"/> encrypted to two recipients, a registry that declares <see cref="Key"/> in it with
/// <see cref="RecordedDate"/>, and a stand-in for sops that answers its version, the stored value of the key and
/// <c>set</c>. Nothing is decrypted or encrypted for real.
/// </summary>
internal sealed class RegistrySetScenario : IDisposable
{
    /// <summary>The encrypted file that the registry names.</summary>
    public const string File = "secrets/app.sops.yaml";

    /// <summary>The declared key.</summary>
    public const string Key = "api_token";

    /// <summary>The date that the registry records before the command runs.</summary>
    public const string RecordedDate = "2020-01-31";

    /// <summary>The value that the command is given.</summary>
    public const string NewValue = "n3w+value/with=signs";

    /// <summary>The identity file that the command is given.</summary>
    public const string Identity = "/keys/id.txt";

    private const string RegistryPath = ".config/sharedkernel-secrets-registry.json";
    private static readonly string[] Recipients = [TestRecipients.First, TestRecipients.Second];
    private readonly SecretsToolScenario _repository = SecretsToolScenario.WithTwoRecipients();

    private RegistrySetScenario(bool keyStored)
    {
        Original = TestRecipients.Yaml(Recipients, dataLines: keyStored ? $"{Key}: {TestRecipients.Encrypted}\n" : string.Empty);
        _repository.Write(File, Original);
        _repository.DeclareCredentials($$"""{"key":"{{Key}}","file":"{{File}}","maxAgeDays":90,"lastChanged":"{{RecordedDate}}"}""");
        OriginalRegistry = System.IO.File.ReadAllText(_repository.PathOf(RegistryPath));
        Sops = new ScriptedToolRunner(Respond);
    }

    /// <summary>Gets the encrypted file as it was before the command ran.</summary>
    public string Original { get; }

    /// <summary>Gets the registry file as it was before the command ran.</summary>
    public string OriginalRegistry { get; }

    /// <summary>Gets the document that the stand-in for <c>sops set</c> writes: the original with a new value of the key.</summary>
    public string Updated { get; } = TestRecipients.Yaml(Recipients, dataLines: $"{Key}: ENC[AES256_GCM,data:bmV3,iv:AAECAwQFBgcICQoLDA0ODxAREhMUFRYXGBkaGxwdHh8=,tag:AAECAwQFBgcICQoLDA0ODw==,type:str]\n");

    /// <summary>Gets the stand-in for sops, with every request that reached it.</summary>
    public ScriptedToolRunner Sops { get; }

    /// <summary>Gets or sets the value that the file stores under the key, as <c>sops decrypt --extract</c> answers it.</summary>
    public string StoredValue { get; set; } = "old-value";

    /// <summary>Gets or sets what sops reports as its version.</summary>
    public string SopsVersion { get; set; } = "sops 3.13.0";

    /// <summary>Gets or sets a value indicating whether <c>sops set</c> fails.</summary>
    public bool SetFails { get; set; }

    /// <summary>Gets the sops commands that ran, in order: <c>version</c>, <c>decrypt</c> or <c>set</c>.</summary>
    public string[] SopsCommands => [.. Sops.Requests.Select(Command)];

    /// <summary>Gets every argument of every sops run.</summary>
    public string[] SopsArguments => [.. Sops.Requests.SelectMany(static request => request.Arguments)];

    /// <summary>Gets today's UTC date as the registry records it.</summary>
    public static string Today => DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Gets the root of the repository.</summary>
    public string Root => _repository.Root;

    /// <summary>Creates the scenario with a value stored under the key.</summary>
    public static RegistrySetScenario WithStoredKey() => new(keyStored: true);

    /// <summary>Creates the scenario with a file that does not hold the key yet.</summary>
    public static RegistrySetScenario WithoutStoredKey() => new(keyStored: false);

    /// <summary>Declares the credentials that <paramref name="entries"/> are, each a JSON object, in place of the one of the scenario.</summary>
    public void Declare(params string[] entries) => _repository.DeclareCredentials(entries);

    /// <summary>Writes <paramref name="content"/> to a file of the repository.</summary>
    public void Write(string relativePath, string content) => _repository.Write(relativePath, content);

    /// <summary>Reads the encrypted file.</summary>
    public async Task<string> ReadFile() => await _repository.Read(File);

    /// <summary>Reads the registry file.</summary>
    public async Task<string> ReadRegistry() => await _repository.Read(RegistryPath);

    /// <summary>Runs <c>registry set</c> for the key with <paramref name="value"/> on standard input, the identity and <paramref name="options"/>.</summary>
    public async Task<ToolRun> Set(string value, params string[] options) =>
        await _repository.RunWithInput(Sops, value, ["registry", "set", Key, "--identity", Identity, .. options]);

    /// <summary>Runs <see cref="Set"/> while the directory of the registry file accepts no new file, and makes it writable again. Not on Windows.</summary>
    public async Task<ToolRun> SetWithReadOnlyRegistryDirectory(string value)
    {
        if (OperatingSystem.IsWindows())
        {
            throw new PlatformNotSupportedException("Windows has no file mode that makes a directory read-only for its owner.");
        }

        var directory = _repository.PathOf(".config");
        var writable = System.IO.File.GetUnixFileMode(directory);
        System.IO.File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            return await Set(value);
        }
        finally
        {
            System.IO.File.SetUnixFileMode(directory, writable);
        }
    }

    /// <summary>Runs <c>registry set</c> for the key with a terminal as standard input.</summary>
    public async Task<ToolRun> SetFromTerminal() =>
        await SecretsToolHarness.RunWithInput(Root, Sops, new RecordedInput(NewValue), isInputTerminal: true, variables: null, ["registry", "set", Key, "--identity", Identity, "--root", Root]);

    /// <summary>Runs <paramref name="arguments"/> with <paramref name="value"/> on standard input.</summary>
    public async Task<ToolRun> Run(string value, params string[] arguments) => await _repository.RunWithInput(Sops, value, arguments);

    /// <inheritdoc />
    public void Dispose() => _repository.Dispose();

    private static string Command(ToolRequest request) =>
        request.Arguments.Contains("--version") ? "version" : request.Arguments.Contains("decrypt") ? "decrypt" : request.Arguments.Contains("set") ? "set" : string.Join(' ', request.Arguments);

    private ToolResult Respond(ToolRequest request)
    {
        switch (Command(request))
        {
            case "version":
                return ScriptedToolRunner.Result(0, SopsVersion + "\n");
            case "decrypt":
                return ScriptedToolRunner.Result(0, StoredValue);
            case "set" when SetFails:
                return ScriptedToolRunner.Result(1, string.Empty, "sops could not set the value");
            case "set":
                System.IO.File.WriteAllText(request.Arguments[^2], Updated, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                return ScriptedToolRunner.Result(0, string.Empty);
            default:
                throw new InvalidOperationException("No such sops run was expected: " + Command(request));
        }
    }
}
