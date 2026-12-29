using System.Runtime.Versioning;
using Microsoft.Win32;

namespace SharedKernel.Workstation;

/// <summary>The Windows host that runs the process, for the account that runs it. Nothing here needs an elevated process.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsEnginePipeHost : IEnginePipeHost
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(5);

    private readonly WindowsEngineFileAccess _files = new();
    private readonly WindowsPipeProcesses _processes = new();

    /// <summary>Gets the key below <c>HKEY_CURRENT_USER</c> whose commands Windows runs at sign-in. Only a test changes it.</summary>
    public string SignInKey { get; init; } = @"Software\Microsoft\Windows\CurrentVersion\Run";

    /// <inheritdoc />
    public string StateDirectory { get; } = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "engine-pipe");

    /// <inheritdoc />
    public void EnsureDirectory(string path)
    {
        if (Directory.Exists(path))
        {
            WindowsAccess.RequireTrustedDirectory(path, WindowsAccess.CurrentAccount().Value);
        }
        else
        {
            _files.CreateDirectory(path);
        }
    }

    /// <inheritdoc />
    public void RequireTrusted(string path) => Require(path, static (list, account) => list.IsTrustedAncestor(account), "change");

    /// <inheritdoc />
    public void RequireClosed(string path) => Require(path, static (list, account) => list.IsClosedToOthers(account), "use");

    /// <inheritdoc />
    public string? SignInCommand(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(SignInKey);
        return key?.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string;
    }

    /// <inheritdoc />
    public void SetSignInCommand(string name, string command)
    {
        using var key = Registry.CurrentUser.CreateSubKey(SignInKey, writable: true);
        key.SetValue(name, command, RegistryValueKind.String);
    }

    /// <inheritdoc />
    public string? UserVariable(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.User);

    /// <inheritdoc />
    public void SetUserVariable(string name, string? value) => Environment.SetEnvironmentVariable(name, value, EnvironmentVariableTarget.User);

    /// <inheritdoc />
    public string? MachineVariable(string name) => Environment.GetEnvironmentVariable(name, EnvironmentVariableTarget.Machine);

    /// <inheritdoc />
    public async Task<PipeOwner?> Owner(string pipe, CancellationToken cancellationToken) => await _processes.Owner(pipe, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public void Start(string program, string arguments) => WindowsPipeProcesses.Start(program, arguments);

    /// <inheritdoc />
    public async Task Stop(PipeOwner owner, CancellationToken cancellationToken) => await _processes.Stop(owner, cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<bool> Answers(string pipe, CancellationToken cancellationToken) => await EnginePing.Answers(pipe, Limit, cancellationToken).ConfigureAwait(false);

    private static void Require(string path, Func<EngineAccessList, string, bool> isAllowed, string verb)
    {
        var account = WindowsAccess.CurrentAccount().Value;
        var directory = Path.GetDirectoryName(path)!;
        if (Directory.Exists(directory))
        {
            WindowsAccess.RequireTrustedDirectory(directory, account);
        }

        FileInfo file = new(path);
        if (file.Exists && !isAllowed(WindowsAccess.Describe(file.GetAccessControl(), file.Attributes), account))
        {
            throw new InvalidOperationException($"{path} must be a file, not a link, that only the account, administrators, and the system can {verb}. Correct its permissions.");
        }
    }
}
