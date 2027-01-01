using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A committed Git checkout with an image recipe in <see cref="Recipe"/>, a directory with the one input that the
/// recipe's <c>SHA256SUMS</c> lists, and a stand-in for the container engine and the rehearsal program, for
/// <c>ci publish-image</c>. Git runs for real; nothing else starts.
/// </summary>
internal sealed class ImagePublishScenario : IDisposable
{
    /// <summary>The recipe directory of the checkout.</summary>
    public const string Recipe = "ci/image";

    /// <summary>The image name that the command pushes to.</summary>
    public const string Name = "registry.example.test/team/ci";

    /// <summary>The image with its tag, as the command is asked to publish it.</summary>
    public const string Image = Name + ":2.0.0";

    /// <summary>The image ID that the stand-in build reports.</summary>
    public const string Id = "sha256:1111111111111111111111111111111111111111111111111111111111111111";

    /// <summary>The manifest digest that the stand-in push reports.</summary>
    public const string Digest = "sha256:2222222222222222222222222222222222222222222222222222222222222222";

    /// <summary>The content of the one input file.</summary>
    public const string InputContent = "input bytes\n";

    /// <summary>The user of the registry login.</summary>
    public const string User = "publisher";

    /// <summary>The password of the registry login.</summary>
    public const string Password = "p4ss/w0rd+with=signs";

    private readonly TemporaryDirectory _checkout = new();
    private readonly TemporaryDirectory _inputs = new();

    private ImagePublishScenario()
    {
    }

    /// <summary>Gets the root of the checkout.</summary>
    public string Root => _checkout.Path;

    /// <summary>Gets the directory that holds the input file.</summary>
    public string Inputs => _inputs.Path;

    /// <summary>Gets the full commit that is checked out.</summary>
    public string Commit { get; private set; } = string.Empty;

    /// <summary>Gets the steps that reached the stand-in, in order: build, rehearse, push, pull, inspect.</summary>
    public List<string> Steps { get; } = [];

    /// <summary>Gets the arguments of each step that reached the stand-in.</summary>
    public Dictionary<string, string[]> Arguments { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the files of the build context when the build ran, each as its relative path and content.</summary>
    public Dictionary<string, string> Context { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the mode of each file of the build context when the build ran; empty on Windows.</summary>
    public Dictionary<string, UnixFileMode> Modes { get; } = new(StringComparer.Ordinal);

    /// <summary>Gets the build context directory that the build received.</summary>
    public string ContextDirectory { get; private set; } = string.Empty;

    /// <summary>Gets the name of the environment variable that holds the password of the registry login; no other scenario has this name.</summary>
    public string PasswordVariable { get; } = "CI_TEST_REGISTRY_PASSWORD_" + Guid.NewGuid().ToString("N").ToUpperInvariant();

    /// <summary>Gets each place where a program got <see cref="Password"/>, as <c>&lt;program or step&gt;: argument</c> or <c>&lt;program or step&gt;: environment</c>.</summary>
    public List<string> Exposures { get; } = [];

    /// <summary>Gets the authentication file that the push received, or an empty string when it received none.</summary>
    public string AuthFile { get; private set; } = string.Empty;

    /// <summary>Gets the content of <see cref="AuthFile"/> when the push ran.</summary>
    public string AuthFileContent { get; private set; } = string.Empty;

    /// <summary>Gets the mode of <see cref="AuthFile"/> when the push ran; <see langword="null"/> on Windows and without a file.</summary>
    public UnixFileMode? AuthFileMode { get; private set; }

    /// <summary>Gets or sets the step that fails, or <see langword="null"/> when every step succeeds.</summary>
    public string? FailingStep { get; set; }

    /// <summary>Gets or sets what the build writes as the image ID.</summary>
    public string BuiltId { get; set; } = Id;

    /// <summary>Gets or sets what the push writes as the digest, or <see langword="null"/> to write no digest file.</summary>
    public string? PushedDigest { get; set; } = Digest;

    /// <summary>Gets or sets the image ID that the registry's copy has when it is read back.</summary>
    public string PulledId { get; set; } = Id[7..];

    /// <summary>Creates the checkout with a committed recipe and the input that its <c>SHA256SUMS</c> lists.</summary>
    public static async Task<ImagePublishScenario> Create(CancellationToken ct, string? sums = null)
    {
        var scenario = new ImagePublishScenario();
        scenario.Write(Recipe + "/Containerfile", "FROM scratch\nCOPY tools/input.bin /input.bin\n");
        scenario.Write(Recipe + "/SHA256SUMS", (sums ?? "{hash}  tools/input.bin\n").Replace("{hash}", Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(InputContent))), StringComparison.Ordinal));
        scenario.Write(".gitignore", Recipe + "/ignored.txt\n");
        scenario.Write("other/file.txt", "not part of the recipe\n");
        Directory.CreateDirectory(Path.Combine(scenario.Inputs, "tools"));
        await File.WriteAllTextAsync(Path.Combine(scenario.Inputs, "tools/input.bin"), InputContent, ct);
        await GitCheckout.Init(scenario.Root, ct);
        await GitCheckout.CommitAll(scenario.Root, ct);
        var head = await RealProcess.Run("git", ["rev-parse", "HEAD"], scenario.Root, ct);
        scenario.Commit = head.Trim();
        return scenario;
    }

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> under the root without committing it.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Runs <c>ci publish-image</c> for the checked-out commit with the rehearsal <c>rehearse --image {image} --</c>.</summary>
    public async Task<CommandRun> Publish() =>
        await Run("publish-image", "--commit", Commit, "--recipe", Recipe, "--inputs", Inputs, "--image", Image, "--source", "https://forge.example.test/team/repo", "--", "rehearse", "--image", "{image}", "--");

    /// <summary>
    /// Runs <c>ci publish-image</c> as <see cref="Publish"/> does, with <paramref name="user"/> as the registry user and
    /// <see cref="PasswordVariable"/> as the variable of the password. The variable holds <paramref name="password"/> for
    /// the run, or is not set when it is <see langword="null"/>. <paramref name="image"/> is the image to push.
    /// </summary>
    public async Task<CommandRun> PublishWithLogin(string? password = Password, string user = User, string image = Image)
    {
        using var variable = new EnvironmentVariableScope(PasswordVariable, password);
        return await Run(
            "publish-image", "--commit", Commit, "--recipe", Recipe, "--inputs", Inputs, "--image", image, "--registry-user", user, "--registry-password-variable", PasswordVariable,
            "--", "rehearse", "--image", "{image}", "--");
    }

    /// <summary>Runs the CI tool with <paramref name="arguments"/> in the checkout and with the environment of this process.</summary>
    public async Task<CommandRun> Run(params string[] arguments)
    {
        var runner = new ScriptedProcessRunner(async (startInfo, _, ct) => new ProcessOutput(0, await Respond(startInfo, ct)));
        var services = new CiToolServices(
            new CiMachine(runner, new ExecutableMap(static command => command), TimeProvider.System),
            static () => throw new InvalidOperationException("publish-image downloads nothing."),
            CandidateDownloadLimits.Default,
            static () => throw new InvalidOperationException("publish-image calls no API."),
            Environment.GetEnvironmentVariable);
        return await RepositoryToolInvocation.Run(Root, arguments, services, TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _checkout.Dispose();
        _inputs.Dispose();
    }

    private async Task<string> Respond(ProcessStartInfo startInfo, CancellationToken ct)
    {
        var fileName = startInfo.FileName;
        string[] arguments = [.. startInfo.ArgumentList];
        var step = fileName == "podman" ? arguments is ["image", "inspect", ..] ? "inspect" : arguments[0] : fileName;
        RecordExposures(startInfo, step);
        if (fileName == "git")
        {
            return await RealProcess.Run(fileName, arguments, startInfo.WorkingDirectory, ct);
        }

        Steps.Add(step);
        Arguments[step] = arguments;
        if (step == "push" && Array.IndexOf(arguments, "--authfile") is >= 0 and var option)
        {
            AuthFile = arguments[option + 1];
            AuthFileContent = await File.ReadAllTextAsync(AuthFile, ct);
            AuthFileMode = OperatingSystem.IsWindows() ? null : File.GetUnixFileMode(AuthFile);
        }

        if (step == FailingStep)
        {
            throw new InvalidOperationException($"{fileName} failed with exit 1.");
        }

        switch (step)
        {
            case "build":
                ContextDirectory = arguments[^1];
                await RecordContext(ContextDirectory, ct);
                await File.WriteAllTextAsync(arguments[Array.IndexOf(arguments, "--iidfile") + 1], BuiltId + "\n", ct);
                return string.Empty;
            case "push" when PushedDigest is not null:
                await File.WriteAllTextAsync(arguments[Array.IndexOf(arguments, "--digestfile") + 1], PushedDigest + "\n", ct);
                return string.Empty;
            case "inspect":
                return PulledId + "\n";
            default:
                return string.Empty;
        }
    }

    private void RecordExposures(ProcessStartInfo startInfo, string step)
    {
        if (startInfo.ArgumentList.Any(static argument => argument.Contains(Password, StringComparison.Ordinal)))
        {
            Exposures.Add(step + ": argument");
        }

        if (startInfo.Environment.Values.Any(static value => value?.Contains(Password, StringComparison.Ordinal) == true))
        {
            Exposures.Add(step + ": environment");
        }
    }

    private async Task RecordContext(string directory, CancellationToken ct)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
        {
            var name = Path.GetRelativePath(directory, file).Replace(Path.DirectorySeparatorChar, '/');
            Context[name] = await File.ReadAllTextAsync(file, ct);
            if (!OperatingSystem.IsWindows())
            {
                Modes[name] = File.GetUnixFileMode(file);
            }
        }
    }
}
