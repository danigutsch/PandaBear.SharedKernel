using System.CommandLine;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SharedKernel.Android.Tests.Unit;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;

namespace SharedKernel.Android.Tool.Tests.Component;

/// <summary>Runs the real command tree with a fake phone, a fake sops and no network, in a directory with a repository and a home.</summary>
internal sealed class PhoneHarness : IDisposable
{
    /// <summary>A declaration with one app that the phone knows and one that it does not know.</summary>
    public const string Declaration = """{"version":1,"apps":[{"name":"First","source":"https://github.com/example/first"},{"name":"New","source":"https://github.com/example/new"}]}""";

    /// <summary>The export of the phone.</summary>
    public const string Export = """{"apps":[{"id":"org.example.first","url":"https://github.com/example/first","author":"example","name":"First","additionalSettings":""}],"settings":null}""";

    private readonly TemporaryDirectory _files = new();

    /// <summary>Creates the repositories.</summary>
    public PhoneHarness()
    {
        Configure(static _ => { });
        Write("secrets/.config/sharedkernel-secrets.json", Rules(TestRecipients.First, TestRecipients.Second));
        Write("apps.json", Declaration);
        Write("export.json", Export);
    }

    /// <summary>Gets the phone.</summary>
    public FakePhone Phone { get; } = new();

    /// <summary>Gets the sops program.</summary>
    public EncryptingSopsTool Sops { get; } = new();

    /// <summary>Gets or sets the content of standard input.</summary>
    public string Input { get; set; } = string.Empty;

    /// <summary>Gets or sets the server in place of the network.</summary>
    public ReleaseServer? Server { get; set; }

    private string Root => IO.FilePaths.ResolveLinks(_files.Path);

    /// <summary>Returns creation rules that encrypt every document of the phone to two recipients.</summary>
    public static string Rules(string first, string second) =>
        $$"""{"version":1,"creationRules":[{"pathRegex":"^phone/","recipients":["{{first}}","{{second}}"],"minimumRecipients":2}]}""";

    /// <summary>Returns the path of a file.</summary>
    public string PathOf(string path) => Path.Combine(Root, path);

    /// <summary>Writes a file.</summary>
    public void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path))!);
        File.WriteAllText(PathOf(path), content);
    }

    /// <summary>Writes the configuration after a change.</summary>
    public void Configure(Action<JsonObject> change)
    {
        JsonObject configuration = new()
        {
            ["version"] = 1,
            ["obtainium"] = new JsonObject
            {
                ["mirrorDirectory"] = Phone.Settings.MirrorDirectory,
                ["importFile"] = Phone.Settings.ImportFile,
                ["declarationDocument"] = "phone/apps.sops.json",
                ["exportDocument"] = "phone/export.sops.json",
                ["exactRecipients"] = 2,
            },
            ["captures"] = new JsonArray(new JsonObject { ["name"] = "feeds", ["directory"] = "sync", ["pattern"] = "feeds*.json", ["document"] = "phone/feeds.sops.json", ["omitMembers"] = new JsonArray("accounts") }),
        };
        change(configuration);
        Write(PhoneConfiguration.RelativePath, configuration.ToJsonString());
    }

    /// <summary>Stores an encrypted document that decrypts to <paramref name="plaintext"/>.</summary>
    public void Encrypt(string path, string plaintext)
    {
        var document = SopsSamples.Json([TestRecipients.First, TestRecipients.Second]) + new string('\n', Sops.Documents.Count + 1);
        Sops.Documents[document] = plaintext;
        Write("secrets/" + path, document);
    }

    /// <summary>Runs a command line.</summary>
    public async Task<CommandRun> Run(params string[] arguments) => await Run(TestContext.Current.CancellationToken, arguments);

    /// <summary>Runs a command line whose words are separated by spaces, with <paramref name="value"/> in place of the word <c>?</c>.</summary>
    public async Task<CommandRun> RunWith(string value, string command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return await Run([.. command.Split(' ').Select(word => word == "?" ? value : word)]);
    }

    /// <summary>Runs a command line that can be canceled.</summary>
    public async Task<CommandRun> Run(CancellationToken cancellationToken, params string[] arguments)
    {
        using InvariantStringWriter output = new();
        using InvariantStringWriter error = new();
        InvocationConfiguration configuration = new() { Output = output, Error = error, EnableDefaultExceptionHandler = false };
        PhoneHost host = new()
        {
            Home = Root,
            Adb = _ => Phone.Client,
            Secrets = new SecretsPrograms
            {
                Runner = new SystemToolRunner(),
                ExecutableResolver = new ExecutableMap(),
                Age = static () => throw new InvalidOperationException("The host has no age."),
                Sops = () => Sops,
            },
            OpenStandardInput = () => new MemoryStream(Encoding.UTF8.GetBytes(Input)),
            CreateHttpClient = () => new HttpClient(Server ?? new ReleaseServer(HttpStatusCode.BadGateway, string.Empty), disposeHandler: false),
            Time = new QuickPollTimeProvider(),
        };
        var exitCode = await PhoneCommandLine.Create(Root, host).Parse(arguments).InvokeAsync(configuration, cancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Phone.Dispose();
        _files.Dispose();
    }
}
