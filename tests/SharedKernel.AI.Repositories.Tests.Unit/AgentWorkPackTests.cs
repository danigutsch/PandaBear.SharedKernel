using System.Text;
using System.Text.Json;

namespace SharedKernel.AI.Repositories.Tests.Unit;

/// <summary>Guards that the pack <c>packs/agent-work</c> gives a repository what the readers of this library expect.</summary>
public sealed class AgentWorkPackTests
{
    private const string Image = "registry.example/sdk:1@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    [Fact]
    public void The_settings_are_valid()
    {
        // Arrange
        var content = AgentWorkPack.Read("sharedkernel-agents.json").Replace("@@agentImage@@", Image, StringComparison.Ordinal);

        // Act
        var settings = AgentConfigurationFile.Parse(Encoding.UTF8.GetBytes(content));

        // Assert
        settings.Image.ShouldBe(Image);
        settings.Setup.ShouldHaveSingleItem().ShouldBe(["dotnet", "restore", "--locked-mode"]);
        settings.Test.ShouldBe(["dotnet", "test", "--no-restore"]);
        settings.TestPaths.ShouldBe(["tests"]);
        settings.Checks.ShouldHaveSingleItem().Command.ShouldBe(["dotnet", "format", "--verify-no-changes", "--no-restore"]);
    }

    [Fact]
    public void The_manifest_declares_the_labels_and_the_path_of_the_settings()
    {
        // Act
        using var manifest = JsonDocument.Parse(AgentWorkPack.Read("repo-pack.json"));

        // Assert
        var labels = manifest.RootElement.GetProperty("labels").EnumerateArray().Select(static label => new RepositoryLabel(
            label.GetProperty("name").GetString()!, label.GetProperty("color").GetString()!, label.GetProperty("description").GetString()!)).ToArray();
        labels.ShouldBe(WorkItemLabels.All);
        manifest.RootElement.GetProperty("files")[0].GetProperty("path").GetString().ShouldBe(AgentConfigurationFile.RelativePath);
    }

    [Theory]
    [InlineData("agent-task.github.yml", "\ndescription: ")]
    [InlineData("agent-task.forgejo.yml", "\nabout: ")]
    public void A_form_asks_for_what_an_issue_needs(string file, string description)
    {
        // Act
        var form = AgentWorkPack.Read(file);

        // Assert
        form.ShouldContain(description, StringComparison.Ordinal);
        form.ShouldContain($"`{WorkItemLabels.Ready}`", StringComparison.Ordinal);
        form.ShouldContain("label: Goal\n", StringComparison.Ordinal);
        form.ShouldContain("label: Acceptance criteria\n", StringComparison.Ordinal);
        form.ShouldContain("value: \"- [ ] \"\n", StringComparison.Ordinal);
    }
}
