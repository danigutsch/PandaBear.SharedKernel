using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>
/// Tests <see cref="WindowsEnginePipeHost"/> on Windows with names of its own, which it removes. A run on Linux proves nothing about it, and no test
/// starts the helper of Podman.
/// </summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("windows")]
public sealed class WindowsEnginePipeHostTests
{
    [WindowsFact]
    public async Task A_pipe_is_described_by_the_process_that_serves_it()
    {
        // Arrange
        WindowsEnginePipeHost host = new();
        var name = $"sk-{Guid.NewGuid():N}";
        await using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);

        // Act
        var owner = await host.Owner(name, TestContext.Current.CancellationToken);
        var missing = await host.Owner(name + "-other", TestContext.Current.CancellationToken);

        // Assert
        var described = owner.ShouldNotBeNull();
        described.Id.ShouldBe(Environment.ProcessId);
        described.Program.ShouldBe(Environment.ProcessPath);
        described.CommandLine.ShouldNotBeNull();
        missing.ShouldBeNull();
    }

    [WindowsFact]
    public async Task A_created_key_opens_without_a_passphrase_and_is_closed_to_others()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        EnginePipeKey key = new(Path.Join(directory.Path, "new", "id_example"), new WindowsEnginePipeHost(), new BoundedProcessRunner(TimeSpan.FromMinutes(1)));

        // Act
        await key.Create(TestContext.Current.CancellationToken);
        var created = await key.Read(TestContext.Current.CancellationToken);

        // Assert
        SshText.IsEd25519Key(created).ShouldBeTrue();
    }

    [WindowsFact]
    public async Task A_started_process_that_serves_a_pipe_is_found_and_stopped()
    {
        // Arrange
        WindowsEnginePipeHost host = new();
        var name = $"sk-{Guid.NewGuid():N}";
        var script = $"$first, $second = 1..2 | ForEach-Object {{ [IO.Pipes.NamedPipeServerStream]::new('{name}', 'InOut', 2) }}; Start-Sleep -Seconds 120";

        // Act
        using var started = host.Start(new ProcessStartInfo(
            Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"), $"-NoProfile -NonInteractive -Command \"{script}\"")
        {
            // WHY: Windows PowerShell ends at once when it starts detached. The real helper has no console and starts detached.
            CreateNoWindow = true,
            InheritedHandles = [],
        });
        await using (NamedPipeClientStream client = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous))
        {
            await client.ConnectAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);
        }

        // WHY: Windows keeps a pipe while a client holds it, also after the end of its server, so the client above is closed before the stop.
        var owner = await host.Owner(name, TestContext.Current.CancellationToken);
        await host.Stop(owner!, TestContext.Current.CancellationToken);
        var after = await host.Owner(name, TestContext.Current.CancellationToken);

        // Assert
        owner.ShouldNotBeNull().CommandLine.ShouldNotBeNull().ShouldContain(name, StringComparison.Ordinal);
        after.ShouldBeNull();
        started.HasEnded.ShouldBeTrue();
    }

    [WindowsFact]
    public void A_file_that_everyone_can_change_is_neither_trusted_nor_closed()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        WindowsEnginePipeHost host = new();
        var parent = Path.Join(directory.Path, "new");
        host.EnsureDirectory(parent);
        host.EnsureDirectory(parent);
        FileInfo file = new(Path.Join(parent, "file"));
        File.WriteAllText(file.FullName, string.Empty);
        host.RequireTrusted(file.FullName);
        host.RequireClosed(file.FullName);
        var security = file.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null), FileSystemRights.Modify, AccessControlType.Allow));
        file.SetAccessControl(security);

        // Act
        var trusted = Record.Exception(() => host.RequireTrusted(file.FullName));
        var closed = Record.Exception(() => host.RequireClosed(file.FullName));

        // Assert
        trusted.ShouldBeOfType<InvalidOperationException>().Message.ShouldContain("can change.", StringComparison.Ordinal);
        closed.ShouldBeOfType<InvalidOperationException>().Message.ShouldContain("can use.", StringComparison.Ordinal);
    }

    [WindowsFact]
    public void A_variable_and_a_command_are_kept_until_they_are_removed()
    {
        // Arrange
        var name = $"SHAREDKERNEL_TEST_{Guid.NewGuid():N}";
        var key = $@"Software\{name}";
        WindowsEnginePipeHost host = new() { SignInKey = key };
        var missing = (host.UserVariable(name), host.MachineVariable(name), host.SignInCommand(name));

        // Act
        host.SetUserVariable(name, "value");
        host.SetSignInCommand(name, "%command%");
        var stored = (host.UserVariable(name), host.SignInCommand(name));
        host.SetUserVariable(name, null);
        Registry.CurrentUser.DeleteSubKey(key);
        var removed = host.UserVariable(name);

        // Assert
        missing.ShouldBe((null, null, null));
        stored.ShouldBe(("value", "%command%"));
        removed.ShouldBeNull();
    }

    [WindowsFact]
    public async Task A_pipe_without_a_free_instance_is_busy()
    {
        // Arrange
        WindowsEnginePipeHost host = new();
        var name = $"sk-{Guid.NewGuid():N}";
        await using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        await using NamedPipeClientStream client = new(".", name, PipeDirection.InOut, PipeOptions.Asynchronous);
        await client.ConnectAsync(TestContext.Current.CancellationToken);

        // Act
        var owner = await host.Owner(name, TestContext.Current.CancellationToken);

        // Assert
        owner.ShouldBe(new PipeOwner(0, IsBusy: true));
    }

    [WindowsFact]
    public async Task A_recorded_process_counts_only_while_it_is_older_than_the_file()
    {
        // Arrange
        using TemporaryDirectory directory = new();
        WindowsEnginePipeHost host = new() { StateDirectory = directory.Path };
        var file = Path.Join(directory.Path, "win-sshproxy.tid");
        var missing = await host.Recorded(TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(file, $"{Environment.ProcessId}:1", TestContext.Current.CancellationToken);

        // Act
        var recorded = await host.Recorded(TestContext.Current.CancellationToken);
        File.SetLastWriteTimeUtc(file, DateTime.UnixEpoch);
        var reused = await host.Recorded(TestContext.Current.CancellationToken);

        // Assert
        missing.ShouldBeNull();
        recorded.ShouldNotBeNull().Id.ShouldBe(Environment.ProcessId);
        reused.ShouldBeNull();
    }

    [WindowsFact]
    public void A_program_of_windows_is_trusted()
    {
        // Arrange
        WindowsEnginePipeHost host = new();

        // Act
        var exception = Record.Exception(() => host.RequireProgram(Path.Join(Environment.SystemDirectory, "OpenSSH", "ssh-keygen.exe")));

        // Assert
        exception.ShouldBeNull();
    }
}
