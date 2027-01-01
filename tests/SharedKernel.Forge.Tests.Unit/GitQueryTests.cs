using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards that a short <c>git</c> call gets its input and returns what <c>git</c> answers.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class GitQueryTests
{
    [Fact]
    public async Task The_real_git_reads_the_input_and_answers()
    {
        // Arrange
        using var directory = new TemporaryDirectory();
        var start = GitStartInfo.Create(directory.Path, ["hash-object", "--stdin"]);

        // Act
        var answer = await GitQuery.Run(start, "hello\n"u8.ToArray(), TestContext.Current.CancellationToken);

        // Assert
        answer.ExitCode.ShouldBe(0, answer.StandardError);
        var hash = Encoding.UTF8.GetString(answer.StandardOutput.Span).Trim();
        hash.ShouldBe("ce013625030ba8dba906f756967f9e9ca394464a");
    }
}
