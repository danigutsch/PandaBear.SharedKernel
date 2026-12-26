namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests reading the answer of <c>git ls-remote</c>.</summary>
public sealed class SigningRemoteTests
{
    private static readonly string First = new('1', 40);
    private static readonly string Second = new('2', 40);

    [Fact]
    public void Only_the_line_with_exactly_the_name_answers()
    {
        // Arrange
        string[] lines = [$"{Second}\t", $"{Second}\trefs/other/refs/heads/topic", $"{First}\trefs/heads/topic"];

        // Act
        var tip = SigningRemote.FindTip(lines, "refs/heads/topic");
        var none = SigningRemote.FindTip(lines, null);
        var missing = SigningRemote.FindTip(lines, "refs/heads/absent");

        // Assert
        tip.ShouldBe(First);
        none.ShouldBeNull();
        missing.ShouldBeNull();
    }

    [Fact]
    public void An_answer_without_a_commit_does_not_pass_for_a_missing_branch()
    {
        // Act
        Action act = static () => SigningRemote.FindTip(["planted\trefs/heads/topic"], "refs/heads/topic");

        // Assert
        act.ShouldThrow<InvalidOperationException>();
    }
}
