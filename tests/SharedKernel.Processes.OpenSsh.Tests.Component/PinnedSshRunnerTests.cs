using System.Diagnostics;
using System.Net;
using SharedKernel.Testing;

namespace SharedKernel.Processes.OpenSsh.Tests.Component;

/// <summary>Checks trust material, exact command arguments, and separation of controller and guest credentials.</summary>
public sealed class PinnedSshRunnerTests
{
    [Fact]
    public async Task Takes_an_immutable_pin_and_preserves_a_quoted_guest_argument()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var pin = Path.Combine(root.Path, "known hosts");
        var identity = Path.Combine(root.Path, "login key");
        await File.WriteAllTextAsync(identity, "synthetic path only", token);
        await File.WriteAllTextAsync(pin, "[127.0.0.1]:2222 " + SyntheticSsh.PublicKey, token);
        var target = new SshTarget(IPAddress.Loopback, 2222, "tester", pin, identity);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, "observed"));
        var tools = new ExecutableMap(name => Path.Combine(root.Path, name));
        var connection = await PinnedSshRunner.Open(target, tools, controller, true, token);
        using var ssh = connection.ShouldBeSuccess();
        await File.WriteAllTextAsync(pin, "changed after opening", token);
        var guest = new ProcessStartInfo("/usr/bin/printf");
        guest.ArgumentList.Add("it's a single $argument");

        // Act
        var result = await ssh.Run(guest, null, token);

        // Assert
        result.StandardOutput.ShouldBe("observed");
        var invocation = controller.Runs.ShouldHaveSingleItem();
        invocation.Arguments.ShouldContain("StrictHostKeyChecking=yes");
        invocation.Arguments.ShouldContain("GlobalKnownHostsFile=none");
        invocation.Arguments.ShouldContain("IdentitiesOnly=yes");
        invocation.Arguments[^1].ShouldContain("'/usr/bin/sudo' '-n' '--'", StringComparison.Ordinal);
        invocation.Arguments[^1].ShouldContain("'it'\\''s a single $argument'", StringComparison.Ordinal);
        var savedPin = await File.ReadAllTextAsync(Path.Combine(invocation.StartInfo.WorkingDirectory, "known_hosts"), token);
        savedPin.TrimEnd().ShouldBe("[127.0.0.1]:2222 " + SyntheticSsh.PublicKey);
    }

    [Theory]
    [InlineData("* ")]
    [InlineData("[127.0.0.1]:2201 ")]
    [InlineData("@cert-authority * ")]
    [InlineData("127.0.0.1 ")]
    public async Task Rejects_an_entry_that_does_not_pin_the_exact_endpoint(string pattern)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var pin = Path.Combine(root.Path, "hosts");
        await File.WriteAllTextAsync(pin, pattern + SyntheticSsh.PublicKey, token);
        var target = new SshTarget(IPAddress.Loopback, 2222, "tester", pin, pin);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));

        // Act
        var result = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        controller.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task Upload_uses_the_same_immutable_pin_and_a_bracketed_address()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var target = await SyntheticSsh.Target(root, token);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var clients = new ExecutableMap(name => Path.Combine(root.Path, name));
        var opened = await PinnedSshRunner.Open(target, clients, controller, true, token);
        using var ssh = opened.ShouldBeSuccess();
        var source = Path.Combine(root.Path, "test payload");

        // Act
        var output = await ssh.Upload(source, "/home/tester/with space", token);

        // Assert
        output.ExitCode.ShouldBe(0);
        var call = controller.Runs.ShouldHaveSingleItem();
        call.StartInfo.FileName.ShouldBe(Path.Combine(root.Path, "scp"));
        call.Arguments.ShouldContain("User=tester");
        call.Arguments.ShouldContain("StrictHostKeyChecking=yes");
        call.Arguments.ShouldContain("-s");
        call.Arguments[^4].ShouldBe(Path.Combine(root.Path, "ssh"));
        call.Arguments[^2].ShouldBe(source);
        call.Arguments[^1].ShouldBe("[::1]:/home/tester/with space");
    }

    [Theory]
    [InlineData("../relative")]
    [InlineData("/data/../elsewhere")]
    [InlineData("/data//file")]
    [InlineData("/data/")]
    public async Task Upload_refuses_an_ambiguous_staging_path(string path)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var target = await SyntheticSsh.Target(root, token);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var opened = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, token);
        using var ssh = opened.ShouldBeSuccess();
        Func<Task> upload = async () => await ssh.Upload(target.IdentityFile, path, token);

        // Act
        var exception = await upload.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("absolute", StringComparison.Ordinal);
        controller.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_bounded_byte_command_preserves_working_directory_and_package_environment_without_its_controller_values()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var target = await SyntheticSsh.Target(root, token);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var opened = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, token);
        using var ssh = opened.ShouldBeSuccess();
        var guest = new ProcessStartInfo("/bin/cat") { WorkingDirectory = "/work/test's directory" };
        guest.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        guest.Environment["OWNER_TOKEN"] = "private-fixture-value";

        // Act
        var client = ssh.CreateCommand(guest);

        // Assert
        client.ArgumentList[^1].ShouldBe("exec '/usr/bin/env' '--chdir=/work/test'\\''s directory' 'LC_ALL=C' 'DEBIAN_FRONTEND=noninteractive' '/bin/cat'");
        client.RedirectStandardInput.ShouldBeTrue();
        client.Environment.ContainsKey("SSH_AUTH_SOCK").ShouldBeFalse();
        controller.Runs.ShouldBeEmpty();
    }

    [Theory]
    [InlineData("two")]
    [InlineData("oversized")]
    [InlineData("empty")]
    [InlineData("encoding")]
    [InlineData("identity")]
    [InlineData("key")]
    [InlineData("user")]
    [InlineData("port")]
    public async Task Refuses_invalid_trust_inputs_before_starting_a_controller_process(string fault)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var target = await SyntheticSsh.Target(root, token);
        switch (fault)
        {
            case "two":
                await File.AppendAllTextAsync(target.KnownHostsFile, "\n::1 " + SyntheticSsh.PublicKey, token);
                break;
            case "oversized":
                await File.WriteAllBytesAsync(target.KnownHostsFile, new byte[16385], token);
                break;
            case "empty":
                await File.WriteAllBytesAsync(target.KnownHostsFile, [], token);
                break;
            case "encoding":
                await File.WriteAllBytesAsync(target.KnownHostsFile, [255], token);
                break;
            case "identity":
                target = target with { IdentityFile = "relative" };
                break;
            case "key":
                await File.WriteAllTextAsync(target.KnownHostsFile, "::1 ssh-ed25519 invalid", token);
                break;
            case "user":
                target = target with { User = "-wrong" };
                break;
            case "port":
                target = target with { Port = 0 };
                break;
        }

        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));

        // Act
        var result = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        controller.Runs.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_login_identity_keeps_the_client_from_selecting_default_keys()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var original = await SyntheticSsh.Target(root, token);
        var literalPath = Path.Combine(root.Path, "test %h login");
        File.Move(original.IdentityFile, literalPath);
        var target = original with { IdentityFile = literalPath };
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var opened = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, token);
        using var session = opened.ShouldBeSuccess();
        File.Delete(literalPath);

        // Act
        var client = session.CreateCommand(new ProcessStartInfo("/bin/true"));

        // Assert
        var expected = literalPath.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("%", "%%", StringComparison.Ordinal);
        client.ArgumentList.ShouldContain("IdentityFile=\"" + expected + "\"");
        client.ArgumentList.ShouldNotContain("-i");
        client.ArgumentList.ShouldContain("IdentityAgent=none");
    }

    [Fact]
    public async Task Disposing_a_session_removes_the_snapshot_and_refuses_new_work()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var root = new TemporaryDirectory();
        var target = await SyntheticSsh.Target(root, token);
        var controller = ScriptedProcessRunner.Returning(new ProcessOutput(0, string.Empty));
        var opened = await PinnedSshRunner.Open(target, new ExecutableMap(name => Path.Combine(root.Path, name)), controller, false, token);
        using var ssh = opened.ShouldBeSuccess();
        var guest = new ProcessStartInfo("/bin/true");
        var scope = ssh.CreateCommand(guest).WorkingDirectory;
        Func<ProcessStartInfo> afterDisposal = () => ssh.CreateCommand(guest);

        // Act
        ssh.Dispose();

        // Assert
        Directory.Exists(scope).ShouldBeFalse();
        afterDisposal.ShouldThrow<ObjectDisposedException>();
    }
}
