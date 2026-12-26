using System.Security.Cryptography;
using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Tests what the review value covers.</summary>
public sealed class SigningReviewTests
{
    [Fact]
    public void The_value_is_the_hash_of_every_field_with_its_length_in_bytes()
    {
        // Arrange
        var expected = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("16:signing-review-1" + "4:sign" + "4:D é" + "5:label" + "5:value" + "7:message")));

        // Act
        var review = new SigningReview("sign", "D é", [("label", "value")], "message");

        // Assert
        review.Value.ShouldBe(expected);
    }

    [Fact]
    public void Text_that_moves_between_fields_changes_the_value()
    {
        // Arrange
        SigningReview original = new("sign", "summary", [("push target", "refs/heads/a"), ("key", "b")], "message");

        // Act
        SigningReview[] others =
        [
            new("sign", "summary", [("push target", "refs/heads/ab"), ("key", "")], "message"),
            new("sign", "summary", [("push target", "refs/heads/a")], "3:key1:b7:message"),
            new("sign", "summary", [("key", "b"), ("push target", "refs/heads/a")], "message"),
            new("signs", "ummary", [("push target", "refs/heads/a"), ("key", "b")], "message"),
        ];

        // Assert
        others.ShouldAllSatisfy(other => other.Value.ShouldNotBe(original.Value));
    }

    [Theory]
    [InlineData("author")]
    [InlineData("author date")]
    [InlineData("remote commit")]
    [InlineData("tracking reference")]
    public void One_other_detail_alone_changes_the_value(string label)
    {
        // Arrange
        (string Label, string Value)[] details =
            [("author", "A <a@example.invalid>"), ("author date", "2020-01-01T00:00:00Z"), ("remote commit", "1"), ("tracking reference", "refs/remotes/origin/topic")];
        SigningReview original = new("sign", "summary", details, "message");

        // Act
        SigningReview other = new("sign", "summary", [.. details.Select(detail => detail.Label == label ? (label, detail.Value + "x") : detail)], "message");

        // Assert
        other.Value.ShouldNotBe(original.Value);
        Action act = () => other.RequireReviewed(original.Value);
        act.ShouldThrow<InvalidOperationException>().Message.ShouldContain("Nothing was signed or pushed.", StringComparison.Ordinal);
    }
}
