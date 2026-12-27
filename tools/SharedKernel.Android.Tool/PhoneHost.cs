using SharedKernel.Processes;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Age;
using SharedKernel.Secrets.Sops;

namespace SharedKernel.Android.Tool;

/// <summary>What the commands use of the host that runs them.</summary>
internal sealed class PhoneHost
{
    /// <summary>Gets the home directory, which the directories of captures are relative to.</summary>
    public required string Home { get; init; }

    /// <summary>Gets what returns adb: the program at an absolute path, or the one on <c>PATH</c> for <see langword="null"/>.</summary>
    public required Func<string?, AdbClient> Adb { get; init; }

    /// <summary>Gets the programs that encrypt and decrypt documents.</summary>
    public required SecretsPrograms Secrets { get; init; }

    /// <summary>Gets what opens standard input.</summary>
    public required Func<Stream> OpenStandardInput { get; init; }

    /// <summary>Gets what creates the client for release metadata.</summary>
    public required Func<HttpClient> CreateHttpClient { get; init; }

    /// <summary>Gets the clock.</summary>
    public TimeProvider Time { get; init; } = TimeProvider.System;

    /// <summary>Creates the handler for release metadata. It follows no redirect, so no other address answers for a release.</summary>
    public static HttpClientHandler CreateHandler() => new() { AllowAutoRedirect = false, UseCookies = false, CheckCertificateRevocationList = true };

    /// <summary>Returns the host that runs this process.</summary>
    public static PhoneHost Current()
    {
        SystemToolRunner runner = new();
        return new PhoneHost
        {
            Home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Adb = static path => path is null ? AdbClient.Find(PathExecutableResolver.Default) : new AdbClient(path),
            Secrets = new SecretsPrograms
            {
                Runner = runner,
                ExecutableResolver = PathExecutableResolver.Default,
                Age = () => ProcessAgeTool.Find(runner, PathExecutableResolver.Default),
                Sops = () => ProcessSopsTool.Find(runner, PathExecutableResolver.Default),
            },
            OpenStandardInput = Console.OpenStandardInput,
            CreateHttpClient = static () => new HttpClient(CreateHandler()),
        };
    }
}
