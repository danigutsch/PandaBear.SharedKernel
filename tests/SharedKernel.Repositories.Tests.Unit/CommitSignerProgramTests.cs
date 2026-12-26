using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests that a program which the operator configured does not start when whoever wrote the commits can replace it.</summary>
public sealed class CommitSignerProgramTests
{
    private const string Refusal = "its program lies inside the repository";

    [Theory]
    [InlineData("gpg.program", "", "", "gpg.program")]
    [InlineData("gpg.ssh.program", "", "", "gpg.ssh.program")]
    [InlineData("gpg.openpgp.program", "", "", "gpg.openpgp.program")]
    [InlineData("gpg.x509.program", "", "", "gpg.x509.program")]
    [InlineData("core.askPass", "", "", "core.askpass")]
    [InlineData("core.gitProxy", "", "", "core.gitproxy")]
    [InlineData("core.gitProxy", "", " for example.invalid", "core.gitproxy")]
    [InlineData("core.sshCommand", "\"", "\" -v", "core.sshcommand")]
    [InlineData("core.editor", "'", "' --wait", "core.editor")]
    [InlineData("credential.helper", "\"", "\"", "credential.helper")]
    [InlineData("credential.helper", "!'", "' --option", "credential.helper")]
    [InlineData("credential.https://user:secret-marker@example.invalid.helper", "! \"", "\"", "credential.*.helper")]
    public async Task A_configured_program_must_be_outside_the_repository(string name, string prefix, string suffix, string reported)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();

        // Act
        await repository.Configure(name, prefix + repository.SlashAt("topic checkout/tools/program") + suffix);
        var inside = await repository.SignHead();
        await repository.Configure(name, prefix + repository.SlashAt("topic checkout/.git/program") + suffix);
        var insideGit = await repository.SignHead();
        await repository.Configure(name, prefix + repository.SlashAt("my programs/program") + suffix);
        var outside = await repository.SignHead();

        // Assert
        inside.ShouldFail(ToolExitCodes.NoResult, $"{reported}: {Refusal}");
        inside.Error.ShouldNotContain("secret-marker", StringComparison.Ordinal);
        inside.Output.ShouldBe(string.Empty);
        insideGit.ShouldFail(ToolExitCodes.NoResult, $"{reported}: {Refusal}");
        outside.ExitCode.ShouldBe(ToolExitCodes.Failed, outside.Error);
    }

    [Theory]
    [InlineData("GIT_SSH", "", "")]
    [InlineData("GIT_SSH_COMMAND", "\"", "\" -v")]
    [InlineData("GIT_ASKPASS", "", "")]
    [InlineData("SSH_ASKPASS", "", "")]
    [InlineData("GIT_EDITOR", "'", "' --wait")]
    [InlineData("GIT_PROXY_COMMAND", "", "")]
    public async Task A_program_of_the_environment_must_be_outside_the_repository(string name, string prefix, string suffix)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();

        // Act
        repository.Inherit(name, prefix + repository.SlashAt("topic checkout/tools/program") + suffix);
        var inside = await repository.SignHead();
        repository.Inherit(name, prefix + repository.SlashAt("my programs/program") + suffix);
        var outside = await repository.SignHead();
        repository.Inherit(name, "program");
        var bare = await repository.SignHead();

        // Assert
        inside.ShouldFail(ToolExitCodes.NoResult, $"{name}: {Refusal}");
        inside.Output.ShouldBe(string.Empty);
        outside.ExitCode.ShouldBe(ToolExitCodes.Failed, outside.Error);
        bare.ExitCode.ShouldBe(ToolExitCodes.Failed, bare.Error);
    }

    [Theory]
    [InlineData("gpg.ssh.program", "program")]
    [InlineData("core.sshCommand", "ssh -i ~/keys/one")]
    [InlineData("core.gitProxy", "none")]
    [InlineData("credential.helper", "")]
    [InlineData("credential.helper", "store --file ~/credentials")]
    [InlineData("credential.helper", "!program tools/argument")]
    public async Task A_program_name_without_a_directory_is_accepted(string name, string value)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Configure(name, value);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ExitCode.ShouldBe(ToolExitCodes.Failed, run.Error);
    }

    [Theory]
    [InlineData("gpg.ssh.program", "tools/program")]
    [InlineData("core.sshCommand", "./program -v")]
    [InlineData("credential.helper", "!tools/program")]
    public async Task A_relative_path_to_a_program_starts_at_the_checkout(string name, string value)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Configure(name, value);

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, Refusal);
    }

    [Fact]
    public async Task An_escaped_space_does_not_end_the_path_of_a_program()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        await repository.Configure("core.sshCommand", repository.SlashAt("topic\\ checkout/program") + " -v");

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "core.sshcommand: " + Refusal);
    }

    [SymbolicLinkTheory]
    [InlineData("gpg.ssh.program", "~/")]
    [InlineData("core.sshCommand", "~/")]
    [InlineData("credential.helper", "!~/")]
    public async Task A_program_of_the_home_directory_is_refused_only_when_a_link_leads_into_the_repository(string name, string prefix)
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        Directory.CreateSymbolicLink(repository.At("home/linked"), repository.Checkout);

        // Act
        await repository.Configure(name, prefix + "linked/program");
        var inside = await repository.SignHead();
        await repository.Configure(name, prefix + "program");
        var outside = await repository.SignHead();

        // Assert
        inside.ShouldFail(ToolExitCodes.NoResult, Refusal);
        outside.ExitCode.ShouldBe(ToolExitCodes.Failed, outside.Error);
    }

    [SymbolicLinkFact]
    public async Task A_program_outside_that_is_a_link_into_the_repository_is_refused()
    {
        // Arrange
        using var repository = await SigningRepository.WithUnsignedHead();
        File.CreateSymbolicLink(repository.At("linked-program"), Path.Join(repository.Checkout, "tracked"));
        repository.Inherit("GIT_CONFIG_COUNT", "1");
        repository.Inherit("GIT_CONFIG_KEY_0", "gpg.ssh.program");
        repository.Inherit("GIT_CONFIG_VALUE_0", repository.At("linked-program"));

        // Act
        var run = await repository.SignHead();

        // Assert
        run.ShouldFail(ToolExitCodes.NoResult, "gpg.ssh.program: " + Refusal);
    }
}
