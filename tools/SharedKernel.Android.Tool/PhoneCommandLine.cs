using System.CommandLine;
using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Android.Tool;

/// <summary>Builds the <c>phone</c> command tree over what the commands take from the machine, so that tests can replace it.</summary>
internal sealed class PhoneCommandLine
{
    /// <summary>Gets the home directory, which the directories of captures are relative to.</summary>
    public string Home { get; init; } = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Gets what returns adb: the program at an absolute path, or the one on <c>PATH</c> for <see langword="null"/>.</summary>
    public Func<string?, AdbClient> Adb { get; init; } = static path => path is null ? AdbClient.Find(PathExecutableResolver.Default) : new AdbClient(path);

    /// <summary>Gets the programs that encrypt and decrypt documents.</summary>
    public SecretsPrograms Secrets { get; init; } = CreateSecrets();

    /// <summary>Gets what opens standard input.</summary>
    public Func<Stream> OpenStandardInput { get; init; } = Console.OpenStandardInput;

    /// <summary>Gets what creates the client for release metadata.</summary>
    public Func<HttpClient> CreateHttpClient { get; init; } = static () => new HttpClient(CreateHandler());

    /// <summary>Gets the clock.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Creates the handler for release metadata. It follows no redirect, so no other address answers for a release.</summary>
    public static HttpClientHandler CreateHandler() => new() { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };

    /// <summary>Creates the root command.</summary>
    /// <param name="workingDirectory">The absolute directory that relative paths and the default root are resolved from.</param>
    /// <exception cref="ArgumentNullException"><paramref name="workingDirectory"/> is <see langword="null"/>.</exception>
    public RootCommand Create(string workingDirectory)
    {
        ArgumentNullException.ThrowIfNull(workingDirectory);
        RootCommand root = new("Manages an Android phone through adb and keeps the state of its apps encrypted. Every plan only compares; only apply changes a file or the phone.");

        // WHY: Consumer caller tests parse command lines with [diagram] without running them.
        root.Directives.Add(new DiagramDirective());
        root.Subcommands.Add(new Command("obtainium", "The apps that Obtainium installs and updates.")
        {
            RenderCommand.Create(workingDirectory, this),
            DeliverCommand.Create(workingDirectory, this),
            ObtainiumCaptureCommand.Create(workingDirectory, this),
        });
        root.Subcommands.Add(PackagesCommand.Create(workingDirectory, this));
        root.Subcommands.Add(ReleasesCommand.Create(workingDirectory, this));
        root.Subcommands.Add(InboxCommand.Create(workingDirectory, this));
        root.Subcommands.Add(QrCommand.Create(workingDirectory, this));
        return root;
    }

    private static SecretsPrograms CreateSecrets()
    {
        SystemToolRunner runner = new();
        return new SecretsPrograms
        {
            Runner = runner,
            ExecutableResolver = PathExecutableResolver.Default,
            Age = () => ProcessAgeTool.Find(runner, PathExecutableResolver.Default),
            Sops = () => ProcessSopsTool.Find(runner, PathExecutableResolver.Default),
        };
    }
}
