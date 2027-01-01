using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Win32;
using SharedKernel.IO;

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
    public string StateDirectory { get; init; } = Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "engine-pipe");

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
    public string? Profile => Environment.GetEnvironmentVariable("USERPROFILE");

    /// <inheritdoc />
    public void RequireProgram(string path)
    {
        var account = WindowsAccess.CurrentAccount().Value;
        FileInfo file = new(path);
        var directory = file.Directory!;
        if (!WindowsAccess.Describe(directory.GetAccessControl(), directory.Attributes).IsTrustedProgram(account)
            || !WindowsAccess.Describe(file.GetAccessControl(), file.Attributes).IsTrustedProgram(account))
        {
            throw new InvalidOperationException($"{path} and its directory must not be links, and only the account, administrators, and the system may change them.");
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
    public async Task<PipeOwner?> Recorded(CancellationToken cancellationToken)
    {
        FileInfo file = new(Path.Join(StateDirectory, "win-sshproxy.tid"));
        if (!file.Exists)
        {
            return null;
        }

        var text = await BoundedReader.ReadAllText(file.FullName, BoundedReader.TextFileLimit, cancellationToken).ConfigureAwait(false);
        return PipeNames.RecordedProcess(text) is { } id
            ? await _processes.Existing(id, file.LastWriteTimeUtc, cancellationToken).ConfigureAwait(false)
            : null;
    }

    /// <inheritdoc />
    public StartedProgram Start(ProcessStartInfo startInfo)
    {
        var process = Process.Start(startInfo) ?? throw new InvalidOperationException($"{startInfo.FileName} did not start.");
        return new StartedProgram(() => process.HasExited, process.Dispose);
    }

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
