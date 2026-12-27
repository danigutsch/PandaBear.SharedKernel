using System.Diagnostics;
using System.Net;

namespace SharedKernel.Processes.OpenSsh.Tests.Component;

/// <summary>Checks trust material, exact command arguments, and separation of controller and guest credentials.</summary>
public sealed class PinnedSshRunnerTests
{
    [Fact]
    public async Task Takes_an_immutable_pin_and_preserves_a_quoted_guest_argument()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = PinnedSshScenario.Answering("observed");
        var pin = scenario.PathOf("known hosts");
        var identity = scenario.PathOf("login key");
        await File.WriteAllTextAsync(identity, "synthetic path only", token);
        await File.WriteAllTextAsync(pin, "[127.0.0.1]:2222 " + SyntheticSsh.PublicKey, token);
        var target = new SshTarget(IPAddress.Loopback, 2222, "tester", pin, identity);
        using var ssh = await scenario.Opened(target, useSudo: true, token);
        await File.WriteAllTextAsync(pin, "changed after opening", token);
        var guest = new ProcessStartInfo("/usr/bin/printf");
        guest.ArgumentList.Add("it's a single $argument");

        // Act
        var result = await ssh.Run(guest, null, token);

        // Assert
        result.StandardOutput.ShouldBe("observed");
        var invocation = scenario.Controller.Runs.ShouldHaveSingleItem();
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
        using var scenario = new PinnedSshScenario();
        var pin = scenario.PathOf("hosts");
        await File.WriteAllTextAsync(pin, pattern + SyntheticSsh.PublicKey, token);
        var target = new SshTarget(IPAddress.Loopback, 2222, "tester", pin, pin);

        // Act
        var result = await scenario.Open(target, useSudo: false, token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        scenario.Controller.ShouldNotHaveStartedAnyProcess();
    }

    [Fact]
    public async Task Upload_uses_the_same_immutable_pin_and_a_bracketed_address()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: true, token);
        var source = scenario.PathOf("test payload");

        // Act
        var output = await ssh.Upload(source, "/home/tester/with space", token);

        // Assert
        output.ExitCode.ShouldBe(0);
        var call = scenario.Controller.Runs.ShouldHaveSingleItem();
        call.StartInfo.FileName.ShouldBe(scenario.PathOf("scp"));
        call.Arguments.ShouldContain("User=tester");
        call.Arguments.ShouldContain("StrictHostKeyChecking=yes");
        call.Arguments.ShouldContain("-s");
        call.Arguments[^4].ShouldBe(scenario.PathOf("ssh"));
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
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: false, token);
        Func<Task> upload = async () => await ssh.Upload(target.IdentityFile, path, token);

        // Act
        var exception = await upload.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldContain("absolute", StringComparison.Ordinal);
        scenario.Controller.ShouldNotHaveStartedAnyProcess();
    }

    [Fact]
    public async Task A_bounded_byte_command_preserves_working_directory_and_package_environment_without_its_controller_values()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: false, token);
        var guest = new ProcessStartInfo("/bin/cat") { WorkingDirectory = "/work/test's directory" };
        guest.Environment["DEBIAN_FRONTEND"] = "noninteractive";
        guest.Environment["OWNER_TOKEN"] = "private-fixture-value";

        // Act
        var client = ssh.CreateCommand(guest);

        // Assert
        client.ArgumentList[^1].ShouldBe("exec '/usr/bin/env' '--chdir=/work/test'\\''s directory' 'LC_ALL=C' 'DEBIAN_FRONTEND=noninteractive' '/bin/cat'");
        client.RedirectStandardInput.ShouldBeTrue();
        client.Environment.ContainsKey("SSH_AUTH_SOCK").ShouldBeFalse();
        scenario.Controller.ShouldNotHaveStartedAnyProcess();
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
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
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

        // Act
        var result = await scenario.Open(target, useSudo: false, token);

        // Assert
        result.IsFailure.ShouldBeTrue();
        scenario.Controller.ShouldNotHaveStartedAnyProcess();
    }

    [Fact]
    public async Task A_missing_login_identity_keeps_the_client_from_selecting_default_keys()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var original = await SyntheticSsh.Target(scenario.Root, token);
        var literalPath = scenario.PathOf("test %h login");
        File.Move(original.IdentityFile, literalPath);
        var target = original with { IdentityFile = literalPath };
        using var session = await scenario.Opened(target, useSudo: false, token);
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
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: false, token);
        var guest = new ProcessStartInfo("/bin/true");
        var scope = ssh.CreateCommand(guest).WorkingDirectory;
        Func<ProcessStartInfo> afterDisposal = () => ssh.CreateCommand(guest);

        // Act
        ssh.Dispose();

        // Assert
        Directory.Exists(scope).ShouldBeFalse();
        afterDisposal.ShouldThrow<ObjectDisposedException>();
    }

    [Fact]
    public async Task A_proxy_command_is_quoted_and_its_percent_signs_are_escaped()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        string[] proxy = ["/opt/it's 100%/relay", "$(id)", "sandboxbr0"];
        var opened = await PinnedSshRunner.Open(target, scenario.Tools, scenario.Controller, useSudo: false, proxy, token);
        using var ssh = opened.ShouldBeSuccess();

        // Act
        var client = ssh.CreateCommand(new ProcessStartInfo("/bin/true"));

        // Assert
        client.ArgumentList.ShouldContain("ProxyCommand='/opt/it'\\''s 100%%/relay' '$(id)' 'sandboxbr0' %h %p");
    }

    [Fact]
    public async Task No_configuration_can_add_a_host_key_source_or_share_the_connection()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: false, token);

        // Act
        var client = ssh.CreateCommand(new ProcessStartInfo("/bin/true"));

        // Assert
        client.ArgumentList.ShouldContain("KnownHostsCommand=none");
        client.ArgumentList.ShouldContain("ControlMaster=no");
        client.ArgumentList.ShouldContain("ControlPath=none");
        client.ArgumentList.ShouldNotContain(static argument => argument.StartsWith("ProxyCommand=", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("relay")]
    [InlineData("/opt/relay\nProxyCommand=other")]
    [InlineData("/opt/back\\slash")]
    public async Task A_proxy_command_that_a_shell_could_read_in_another_way_is_refused(string program)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        Func<Task> open = async () => await PinnedSshRunner.Open(target, scenario.Tools, scenario.Controller, useSudo: false, [program], token);

        // Act
        await open.ShouldThrow<ArgumentException>();

        // Assert
        scenario.Controller.ShouldNotHaveStartedAnyProcess();
    }

    [Theory]
    [InlineData("BatchMode=yes")]
    [InlineData("HostKeyAlgorithms=ssh-ed25519")]
    [InlineData("UserKnownHostsFile=known_hosts")]
    [InlineData("GlobalKnownHostsFile=none")]
    [InlineData("ForwardAgent=no")]
    [InlineData("ForwardX11=no")]
    [InlineData("ClearAllForwardings=yes")]
    public async Task Every_client_ignores_the_configuration_files_and_forwards_nothing(string option)
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        using var ssh = await scenario.Opened(target, useSudo: false, token);

        // Act
        var command = ssh.CreateCommand(new ProcessStartInfo("/bin/true"));
        await ssh.Upload(target.IdentityFile, "/home/tester/file", token);

        // Assert
        string[][] clients = [[.. command.ArgumentList], [.. scenario.Controller.Runs.ShouldHaveSingleItem().Arguments]];
        clients.ShouldAllSatisfy(arguments =>
        {
            arguments[..2].ShouldBe(["-F", "none"]);
            arguments.ShouldContain(option);
        });
    }

    [Fact]
    public async Task A_proxy_command_runs_in_the_shell_of_the_system_and_not_of_the_account()
    {
        // Arrange
        var token = TestContext.Current.CancellationToken;
        using var scenario = new PinnedSshScenario();
        var target = await SyntheticSsh.Target(scenario.Root, token);
        var opened = await PinnedSshRunner.Open(target, scenario.Tools, scenario.Controller, useSudo: false, ["/opt/relay"], token);
        using var ssh = opened.ShouldBeSuccess();

        // Act
        var command = ssh.CreateCommand(new ProcessStartInfo("/bin/true"));
        await ssh.Upload(target.IdentityFile, "/home/tester/file", token);

        // Assert
        command.Environment["SHELL"].ShouldBe("/bin/sh");
        scenario.Controller.Runs.ShouldHaveSingleItem().StartInfo.Environment["SHELL"].ShouldBe("/bin/sh");
    }
}
