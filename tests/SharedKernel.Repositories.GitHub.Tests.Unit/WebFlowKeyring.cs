using System.Runtime.Versioning;

namespace SharedKernel.Repositories.GitHub.Tests.Unit;

/// <summary>
/// A key file and a <c>gpg</c> script that answers from files and records its calls, so that no test reads or changes the
/// keyring of this machine.
/// </summary>
[UnsupportedOSPlatform("windows")]
internal sealed class WebFlowKeyring : IDisposable
{
    private const string KeyText = "synthetic key file\n";
    private readonly TemporaryDirectory _directory = new();

    /// <summary>Creates a key file with the listed keys and an empty keyring.</summary>
    public WebFlowKeyring(params string[] fingerprints)
    {
        File.WriteAllText(At("key.asc"), KeyText);
        File.WriteAllText(At("shown"), string.Concat(fingerprints.Select(static fingerprint => Listing("-", fingerprint))));
        FakeExecutable.WriteScript(At("gpg"),
            $"""
            cd {FakeExecutable.Quote(_directory.Path)}
            printf '%s\n' "$*" >> calls
            env >> environment
            case "$*" in
                *--show-keys*) cat > shown-input; cat shown ;;
                *--list-keys*) cat listed 2>/dev/null || exit 2 ;;
                *--import*) cat > imported ;;
                *) exit 1 ;;
            esac

            """);
    }

    /// <summary>Gets the calls of <c>gpg</c>.</summary>
    public string[] Calls => File.ReadAllLines(At("calls"));

    /// <summary>Gets the environment of <c>gpg</c>.</summary>
    public string[] Environment => File.ReadAllLines(At("environment"));

    /// <summary>Gets whether <c>gpg</c> imported exactly the bytes that it had shown.</summary>
    public bool ImportedTheCheckedBytes => File.Exists(At("imported")) && File.ReadAllText(At("imported")) == KeyText && File.ReadAllText(At("shown-input")) == KeyText;

    /// <summary>Gets whether <c>gpg</c> imported something.</summary>
    public bool Imported => File.Exists(At("imported"));

    /// <summary>Puts the key into the keyring.</summary>
    public void Hold(string validity) => File.WriteAllText(At("listed"), Listing(validity, GitHubWebFlowKey.Fingerprint));

    /// <summary>Makes the directory of the key file and of <c>gpg</c> a checkout.</summary>
    public void BecomeCheckout() => Directory.CreateDirectory(At(".git"));

    /// <summary>Gets whether <c>gpg</c> ran.</summary>
    public bool Ran => File.Exists(At("calls"));

    /// <summary>Checks or imports the key.</summary>
    public async Task<CommandRun> Import(bool apply)
    {
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        ExecutableMap programs = new([new("gpg", At("gpg"))]);
        var host = new SigningHost(
            _ => programs,
            new Dictionary<string, string?>(StringComparer.Ordinal) { ["GH_TOKEN"] = "credential-marker" },
            TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        var exitCode = await GitHubWebFlowKey.Import(At("key.asc"), host, apply, output, error, TestContext.Current.CancellationToken);
        return new CommandRun(exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Returns what <c>gpg --with-colons</c> writes for a key with a subkey.</summary>
    public static string Listing(string validity, string fingerprint) =>
        $"pub:{validity}:255:22:B5690EEEBB952194:1:2:::-:::sc::::::23::0:\nfpr:::::::::{fingerprint}:\nuid:-::::1::X::GitHub <noreply@github.com>::::::::::0:\nsub:-:255:18:AAAA:1:2::::::e::::::23:\nfpr:::::::::1111111111111111111111111111111111111111:\n";

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();

    private string At(string name) => Path.Join(_directory.Path, name);
}
