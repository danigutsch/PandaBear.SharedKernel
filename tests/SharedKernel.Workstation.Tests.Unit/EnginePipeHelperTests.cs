namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which processes <see cref="EnginePipeHelper"/> takes for its own, and which commands Windows can run at sign-in.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class EnginePipeHelperTests
{
    private const string Program = @"C:\Program Files\Podman\win-sshproxy.exe";
    private const string State = @"C:\Users\Some One\engine-pipe";
    private const string Rest = @"npipe:////./pipe/docker_engine ssh://example@127.0.0.1:2222/a.sock?secure=true ""C:\Users\Some One\id""";

    [Fact]
    public void Paths_with_spaces_stay_one_argument()
    {
        // Arrange
        EnginePipeHelper helper = new(Program, State, "docker_engine", "ssh://example@127.0.0.1:2222/a.sock", @"C:\Users\Some One\id");

        // Act
        var commandLine = helper.CommandLine;

        // Assert
        commandLine.ShouldBe($"\"{Program}\" pipe \"{State}\" {Rest}");
    }

    [Theory]
    [InlineData($"\"{Program}\" pipe \"{State}\" {Rest}", true, true)]
    [InlineData($"\"{Program}\"  pipe \"{State}\" {Rest} ", true, true)]
    [InlineData($"\"{Program}\" pipe \"{State}\" npipe:////./pipe/other", false, false)]
    [InlineData($"\"{Program}\" -debug \"{State}\" {Rest}", true, false)]
    [InlineData($"\"{Program}\" pipe C:\\other {Rest}", false, false)]
    [InlineData("", false, false)]
    [InlineData(null, false, false)]
    public void The_state_directory_tells_an_own_process(string? commandLine, bool isOwn, bool isCurrent)
    {
        // Arrange
        EnginePipeHelper helper = new(Program, State, "docker_engine", "ssh://example@127.0.0.1:2222/a.sock", @"C:\Users\Some One\id");
        PipeOwner owner = new(1, Program, commandLine);

        // Act
        var result = (helper.IsOwn(owner), helper.IsCurrent(owner));

        // Assert
        result.ShouldBe((isOwn, isCurrent));
    }

    [Theory]
    [InlineData("C:\\a\"b", "has a quote.")]
    [InlineData("C:\\012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789012345678901234567890123456789", "Choose a shorter identityFile.")]
    public void A_command_that_windows_cannot_run_at_sign_in_is_refused(string identity, string reason)
    {
        // Arrange
        EnginePipeHelper helper = new(Program, State, "docker_engine", "ssh://example@127.0.0.1:2222/run/user/1234/podman/podman.sock", identity);
        Action require = helper.Require;

        // Act
        var exception = require.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldEndWith(reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"D:\Former\WIN-SSHPROXY.EXE", true)]
    [InlineData(@"D:\Former\other.exe", false)]
    [InlineData(null, false)]
    public void A_helper_of_a_former_podman_is_an_own_process(string? program, bool expected)
    {
        // Arrange
        EnginePipeHelper helper = new(Program, State, "docker_engine", "ssh://example@127.0.0.1:2222/a.sock", @"C:\Users\Some One\id");
        PipeOwner owner = new(1, program, $"\"{program}\" pipe \"{State}\" {Rest}");

        // Act
        var result = (helper.IsOwn(owner), helper.IsCurrent(owner));

        // Assert
        result.ShouldBe((expected, false));
    }

    [Fact]
    public void The_helper_gets_no_forge_token()
    {
        // Arrange
        using EnvironmentVariableScope token = new("FORGEJO_TOKEN", "example");
        EnginePipeHelper helper = new(Program, State, "docker_engine", "ssh://example@127.0.0.1:2222/a.sock", @"C:\Users\Some One\id");

        // Act
        var startInfo = helper.StartInfo(@"C:\Users\Some One");

        // Assert
        startInfo.Environment.ContainsKey("FORGEJO_TOKEN").ShouldBeFalse();
        startInfo.UseShellExecute.ShouldBeFalse();
    }
}
