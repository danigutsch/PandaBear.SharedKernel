using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>A throwaway directory of a real Windows host, and what writes private files of the current account to it.</summary>
[SupportedOSPlatform("windows")]
internal sealed class PrivateFilesScenario : IDisposable
{
    private readonly TemporaryDirectory _directory = new();
    private readonly WindowsFileSystem _system = new();
    private readonly SecurityIdentifier _account;

    /// <summary>Creates the scenario.</summary>
    public PrivateFilesScenario()
    {
        using var identity = WindowsIdentity.GetCurrent();
        _account = identity.User!;
        Files = new PrivateFiles(_account);
        Task = WindowsTaskScenario.Declare() with { CredentialFile = PathOf(@"restic\restic.env") };
        Credentials = new RepositoryCredentials(new Uri(Task.Repository), "repository-value", Task.Account, "account-value");
        CredentialFile = new WindowsCredentialFile(Task, _system, Files, _account.Value);
    }

    /// <summary>Gets what writes the files.</summary>
    public PrivateFiles Files { get; }

    /// <summary>Gets the declaration of a credential file whose directory does not exist.</summary>
    public WindowsTaskDeclaration Task { get; }

    /// <summary>Gets the credentials for the declaration.</summary>
    public RepositoryCredentials Credentials { get; }

    /// <summary>Gets the credential file.</summary>
    public WindowsCredentialFile CredentialFile { get; }

    /// <summary>Returns a path in the directory.</summary>
    public string PathOf(string name) => Path.Join(_directory.Path, name);

    /// <summary>Reports whether a file belongs to the account and gives access to nobody else.</summary>
    public bool IsPrivateFile(string path)
    {
        using var stream = _system.Open(path, out var access);
        return access!.IsPrivateTo(_account.Value);
    }

    /// <summary>Reports whether a directory belongs to the account and gives access to nobody else.</summary>
    public bool IsPrivateDirectory(string path) => _system.DirectoryAccess(path).IsPrivateTo(_account.Value);

    /// <summary>Lets every account of the host read a file.</summary>
    public static void OpenUp(string path)
    {
        FileInfo file = new(path);
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Read, AccessControlType.Allow));
        file.SetAccessControl(security);
    }

    /// <inheritdoc />
    public void Dispose() => _directory.Dispose();
}
