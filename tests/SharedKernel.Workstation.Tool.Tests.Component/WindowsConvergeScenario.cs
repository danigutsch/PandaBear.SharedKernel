using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using SharedKernel.Packages;
using SharedKernel.Secrets;
using SharedKernel.Secrets.Tests.Unit;
using SharedKernel.Workstation.Tests.Unit;

namespace SharedKernel.Workstation.Tool.Tests.Component;

/// <summary>A real Windows directory with an encrypted document, its rules, and the files of the externals and the packages, whose access control lists a test changes.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsConvergeScenario : IDisposable
{
    private const string PrivateFiles = """ "privateFiles": { "receipt": "receipt", "files": [{ "target": "new/token", "format": "raw", "member": "token" }] } """;
    private const string Declaration = """ "documents": { "privateFiles": { "file": "hosts/example.sops.json", "member": "applications" } } """;

    /// <summary>Creates the files with the access control lists that they take from the temporary directory of the account.</summary>
    public WindowsConvergeScenario()
    {
        Harness = new WorkstationHarness(PrivateFiles + "," + Declaration) { IsWindows = true };
        Documents = new EncryptedDocuments(Harness);
        Harness.Write(ExternalsConfiguration.RelativePath, """{ "version": 1 }""");
        Harness.Write(PackagesConfiguration.RelativePath, """{ "version": 1, "packages": {} }""");
    }

    /// <summary>Gets the host.</summary>
    public WorkstationHarness Harness { get; }

    /// <summary>Gets the encrypted files.</summary>
    public EncryptedDocuments Documents { get; }

    /// <summary>Gets the delivered file.</summary>
    public string Delivered => PathOf("new/token");

    /// <summary>Returns the full path of a file or directory below the root.</summary>
    public string PathOf(string path) => Path.GetFullPath(Path.Join(Harness.Root, path));

    /// <summary>Runs <c>converge plan</c> or <c>converge apply</c>, the latter with the identity file.</summary>
    public async Task<CommandRun> Run(string mode) => await Harness.Run(["converge", mode, .. mode == "apply" ? Documents.Identity : []]);

    /// <summary>Declares only the identity of Git, from the item of a vault in a distribution.</summary>
    public void UseVault(string note)
    {
        Harness.Configure("""
            "privateFiles": { "receipt": "new/receipt", "files": [{ "target": "new/git/identity", "format": "git-identity", "member": "git", "signingKeys": ["~/.ssh/example.pub"] }] },
            "documents": { "privateFiles": { "vaultItem": "files" } }
            """);
        Harness.Write(VaultConfiguration.RelativePath, """{ "version": 1, "program": "~/.cargo/bin/rbw", "distribution": "Example" }""");
        Harness.Write(".ssh/example.pub", $"ssh-ed25519 {SshKeys.Ed25519(1)} example\n");
        Harness.Vault = new FakeVault { Items = { ("files", note) } };
    }

    /// <summary>Adds an entry to the access control list of a file.</summary>
    public void AddToFile(string path, WellKnownSidType account, FileSystemRights rights, AccessControlType type)
    {
        FileInfo file = new(PathOf(path));
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(account, null), rights, type));
        file.SetAccessControl(security);
    }

    /// <summary>Adds an allowing entry to the access control list of a directory.</summary>
    /// <param name="path">The directory below the root, or nothing for the root.</param>
    /// <param name="rights">The rights of the authenticated users.</param>
    /// <param name="inheritance">What takes the entry over.</param>
    /// <param name="propagation">Whether the entry counts for the directory itself.</param>
    public void AddToDirectory(string path, FileSystemRights rights, InheritanceFlags inheritance = InheritanceFlags.None, PropagationFlags propagation = PropagationFlags.None)
    {
        DirectoryInfo directory = new(PathOf(path));
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), rights, inheritance, propagation, AccessControlType.Allow));
        directory.SetAccessControl(security);
    }

    /// <summary>Moves the document away and puts a link to it in its place.</summary>
    public void LinkDocument()
    {
        var file = PathOf(EncryptedDocuments.Hosts);
        File.Move(file, file + ".moved");
        _ = File.CreateSymbolicLink(file, file + ".moved");
    }

    /// <summary>Moves the directory of the document away and puts a junction to it in its place, which needs no right.</summary>
    public async Task JoinDirectory()
    {
        var directory = PathOf("hosts");
        Directory.Move(directory, directory + "-moved");
        var output = await new BoundedProcessRunner(TimeSpan.FromMinutes(1)).Run(
            new System.Diagnostics.ProcessStartInfo(
                Path.Join(Environment.SystemDirectory, "cmd.exe"), ["/d", "/c", "mklink", "/J", directory, directory + "-moved"])
            {
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
            },
            null,
            TestContext.Current.CancellationToken);
        output.ExitCode.ShouldBe(0, output.StandardError);
    }

    /// <inheritdoc />
    public void Dispose() => Harness.Dispose();
}
