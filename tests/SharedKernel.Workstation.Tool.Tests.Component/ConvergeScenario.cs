using System.Formats.Tar;
using System.Security.Cryptography;
using SharedKernel.IO;
using SharedKernel.Packages;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>Runs <c>converge</c> on a Linux host that differs from every section that it is given, and that changes as its programs are told.</summary>
internal sealed class ConvergeScenario : IDisposable
{
    /// <summary>One copied file.</summary>
    public const string HomeFiles = """ "homeFiles": { "files": [{ "source": "tool.conf", "target": "new/tool.conf", "kind": "managed" }] } """;

    /// <summary>One ufw rule, which only root can read.</summary>
    public const string Ufw = """ "ufw": { "rules": [{ "port": "8443/tcp", "action": "allow" }] } """;

    /// <summary>One dconf key.</summary>
    public const string Dconf = """ "dconf": { "settings": { "/org/example/size": "5" } } """;

    private const string SystemPackage = "example-tool";
    private const string Crate = "example-crate";

    private readonly HashSet<string> _done = [];

    /// <summary>Creates a host for the sections.</summary>
    public ConvergeScenario(params string[] sections)
    {
        Harness = new WorkstationHarness(string.Join(',', sections), Answer);
        Harness.Write("tool.conf", "example");
        Harness.Write("usr/bin/dconf", string.Empty);
        Harness.Write("usr/sbin/ufw", string.Empty);
        Harness.Write("etc/default/ufw", "IPV6=no\n");
        Harness.Write("etc/ufw/ufw.conf", "ENABLED=yes\n");
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets or sets what happens when a program changes the host, before the change.</summary>
    public Action<string> Changing { get; set; } = static _ => { };

    /// <summary>Gets or sets what decides that a change fails.</summary>
    public Func<string, bool> Fails { get; set; } = static _ => false;

    /// <summary>Gets or sets what <c>stat</c> prints for <c>sudo</c>: a program that runs as its owner without a value.</summary>
    public ProcessOutput SudoStatus { get; set; } = new(0, "89ed\n");

    /// <summary>Gets or sets the answer of <c>sudo -k</c>.</summary>
    public ProcessOutput Forgotten { get; set; } = new(0, string.Empty);

    /// <summary>Gets or sets what happens when <c>sudo</c> is told to forget its credentials.</summary>
    public Action Forgetting { get; set; } = static () => { };

    /// <summary>Gets the copied file.</summary>
    public string HomeFile => Path.Join(Harness.Root, "new/tool.conf");

    /// <summary>Declares a release asset for <c>share/tool</c> whose archive with one file is in the repository.</summary>
    /// <param name="sha256">The declared SHA-256 of the archive, or <see langword="null"/> for the right one.</param>
    public async Task WriteExternal(string? sha256 = null)
    {
        const string archive = "files/tool.tar";
        Harness.Write("files/tree/tool.txt", "tool");
        var tree = Path.Join(Harness.Root, "files/tree");
        var path = Path.Join(Harness.Root, archive);
        await TarFile.CreateFromDirectoryAsync(tree, path, includeBaseDirectory: false, TestContext.Current.CancellationToken);
        sha256 ??= Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken)));
        var treeSha256 = await FileTree.Digest(tree, TestContext.Current.CancellationToken);
        Harness.Write(ExternalsConfiguration.RelativePath, $$"""
            {
              "version": 1,
              "archives": [{
                "url": "https://downloads.example.invalid/tool.tar", "localSource": "{{archive}}", "format": "tar",
                "sha256": "{{sha256}}", "treeSha256": "{{treeSha256}}", "target": "share/tool"
              }]
            }
            """);
    }

    /// <summary>Declares a package that root installs, and one that the account installs with a program that it could replace.</summary>
    public void WritePackages()
    {
        Harness.Write(PackagesConfiguration.RelativePath, $$"""{ "version": 1, "packages": { "apt": ["{{SystemPackage}}"], "cargo": ["{{Crate}}=1.2.3"] } }""");
        Harness.Executables.Set("dpkg-query", "/usr/bin/dpkg-query");
        Harness.Executables.Set("cargo", "/example/cargo");
        Harness.Executables.Set("cargo-binstall", "/example/cargo-binstall");
    }

    /// <summary>Runs <c>converge plan</c>.</summary>
    public async Task<CommandRun> Plan(params string[] options) => await Harness.Run(["converge", "plan", .. options]);

    /// <summary>Runs <c>converge apply</c>.</summary>
    public async Task<CommandRun> Apply(params string[] options) => await Harness.Run(["converge", "apply", .. options]);

    /// <summary>Returns the summary of a run: the name of each section and its outcome, in the order of the lines.</summary>
    public static string[] Outcomes(CommandRun run)
    {
        const string prefix = "converge: ";
        return
        [
            .. run.Output.Split('\n')
                .Where(static line => line.StartsWith(prefix, StringComparison.Ordinal))
                .Select(static line => line[prefix.Length..]),
        ];
    }

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();

    private ProcessOutput Answer(RecordedProcessRun run)
    {
        if (run.FileName != "/usr/bin/sudo")
        {
            return Program([run.FileName, .. run.Arguments]);
        }

        if (run.Arguments is ["-k"])
        {
            Forgetting();
            return Forgotten;
        }

        return Program([.. run.Arguments.SkipWhile(static argument => argument != "-i").Skip(1).SkipWhile(static argument => !argument.StartsWith('/', StringComparison.Ordinal))]);
    }

    private ProcessOutput Program(string[] command) => (Path.GetFileName(command[0]), command[1..]) switch
    {
        ("stat", _) => SudoStatus,
        ("ufw", ["status"]) => new ProcessOutput(0, "Status: active\n" + (_done.Contains("ufw") ? "8443/tcp ALLOW Anywhere\n" : string.Empty)),
        ("dconf", ["read", _]) => new ProcessOutput(0, _done.Contains("dconf") ? "5\n" : "\n"),
        ("dpkg-query", _) => new ProcessOutput(0, _done.Contains("apt-get") ? $"{SystemPackage}\t1.0\tii \n" : string.Empty),
        ("apt-cache", _) => new ProcessOutput(0, $"Package: {SystemPackage}\n"),
        ("cargo", _) => new ProcessOutput(0, _done.Contains("cargo-binstall") ? $"{Crate} v1.2.3:\n" : string.Empty),
        (var name and ("ufw" or "dconf" or "apt-get" or "cargo-binstall"), _) => Change(name),
        _ => throw new InvalidOperationException($"The host got {string.Join(' ', command)}."),
    };

    private ProcessOutput Change(string name)
    {
        Changing(name);
        if (Fails(name))
        {
            return new ProcessOutput(1, string.Empty, "refused");
        }

        _done.Add(name);
        return new ProcessOutput(0, string.Empty);
    }
}
