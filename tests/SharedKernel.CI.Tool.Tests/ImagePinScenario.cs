namespace SharedKernel.CI.Tool.Tests;

/// <summary>
/// A committed Git checkout whose workflow files name the job image <see cref="Image"/> at <see cref="OldReference"/>,
/// for <c>ci update-image-pin</c>. Git runs for real; nothing else starts.
/// </summary>
internal sealed class ImagePinScenario : IDisposable
{
    /// <summary>The image name that the command is asked to move.</summary>
    public const string Image = "registry.example.test/team/ci";

    /// <summary>The tag the command is asked to write.</summary>
    public const string NewTag = "2.0.0";

    /// <summary>The digest the command is asked to write.</summary>
    public const string NewDigest = "sha256:fedcba9876543210fedcba9876543210fedcba9876543210fedcba9876543210";

    /// <summary>The reference that the workflow files name before the command runs.</summary>
    public const string OldReference = Image + ":1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>The reference that the workflow files name after the command wrote them.</summary>
    public const string NewReference = Image + ":" + NewTag + "@" + NewDigest;

    /// <summary>The Forgejo workflow of the checkout.</summary>
    public const string Check = ".forgejo/workflows/check.yml";

    /// <summary>The GitHub workflow of the checkout, which has Windows line endings.</summary>
    public const string Ci = ".github/workflows/ci.yml";

    private readonly TemporaryDirectory _directory = new();

    private ImagePinScenario()
    {
    }

    /// <summary>Gets the root of the checkout.</summary>
    public string Root => _directory.Path;

    /// <summary>
    /// Creates the checkout and commits a Forgejo workflow with a job image, a comment and a matrix of two images, and a
    /// GitHub workflow with Windows line endings, a container image, a service of the same image and a service of another.
    /// </summary>
    public static async Task<ImagePinScenario> Create(CancellationToken ct)
    {
        var scenario = new ImagePinScenario();
        scenario.Write(Check, CheckWorkflow(OldReference));
        scenario.Write(Ci, CiWorkflow(OldReference));
        await GitCheckout.Init(scenario.Root, ct);
        await GitCheckout.CommitAll(scenario.Root, ct);
        return scenario;
    }

    /// <summary>The Forgejo workflow as it reads when its three references of the image are <paramref name="reference"/>.</summary>
    public static string CheckWorkflow(string reference) => $$$"""
        on: push
        jobs:
          check:
            runs-on: docker
            # The image is built from this repository.
            container: {{{reference}}}
            steps:
              - run: "true"
          matrix:
            runs-on: docker
            strategy:
              matrix:
                image:
                  - {{{reference}}} # current
                  - registry.example.test/team/ci-extra:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef
                  - mirror.example.test/registry.example.test/team/ci:1.2.3@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef
            container: ${{ matrix.image }}
            services:
              cache:
                image: '{{{reference}}}'
            steps:
              - run: "true"

        """;

    /// <summary>The GitHub workflow, with Windows line endings, as it reads when its reference of the image is <paramref name="reference"/>.</summary>
    public static string CiWorkflow(string reference) => $"""
        on: push
        jobs:
          test:
            runs-on: ubuntu-latest
            container:
              image: {reference}
            steps:
              - run: "true"

        """.ReplaceLineEndings("\r\n");

    /// <summary>Writes <paramref name="content"/> to <paramref name="path"/> under the root without committing it.</summary>
    public void Write(string path, string content)
    {
        var file = Path.Combine(Root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    /// <summary>Reads the file at <paramref name="path"/> under the root.</summary>
    public string Read(string path) => File.ReadAllText(Path.Combine(Root, path));

    /// <summary>Runs <c>ci update-image-pin</c> for <see cref="Image"/>, <see cref="NewTag"/> and <see cref="NewDigest"/> with further <paramref name="arguments"/>.</summary>
    public async Task<CommandRun> Update(params string[] arguments) =>
        await Run(["update-image-pin", "--image", Image, "--tag", NewTag, "--digest", NewDigest, .. arguments]);

    /// <summary>Runs the CI tool with <paramref name="arguments"/> in the checkout.</summary>
    public async Task<CommandRun> Run(params string[] arguments) =>
        await RepositoryToolInvocation.Run(Root, arguments, GitCheckout.RealGit(new ProcessLog()), TestContext.Current.CancellationToken);

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
