using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a server which answers with a malformed, hostile or surprising body is refused without a write, and that live differences of every kind are named by the plan.</summary>
public sealed class VaultwardenHostileServerTests
{
    /// <summary>The answers to corrupt, by path suffix and shape.</summary>
    public static TheoryData<string, string, string> Hostile => new()
    {
        { "identity/connect/token", "no-key", "The server's answer holds no account keys." },
        { "identity/connect/token", "bad-private-key", "The server's keys do not open with the derived key." },
        { "api/sync", "no-profile-id", "The server's profile holds no account id." },
        { "api/sync", "two-organizations", "The account belongs to several organizations with the declared name." },
        { "api/sync", "organization-key-garbage", "The organization's key does not open with the account's keys." },
        { "collections", "no-data", "The collection list is malformed." },
        { "collections", "no-id", "The collection list is malformed." },
        { "identity/connect/token", "token-not-text", "The server's answer was incomplete, oversized or not in the documented shape." },
        { "api/ciphers/organization-details", "no-data", "The item list is malformed." },
    };

    [Theory]
    [MemberData(nameof(Hostile))]
    public async Task A_malformed_answer_is_refused_and_nothing_is_written(string path, string shape, string message)
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Rewrite = (requested, body) => requested.EndsWith(path, StringComparison.Ordinal) ? VaultwardenAnswers.Corrupt(shape, body) : body;
        var writes = f.Server.Writes.Count;
        var result = await f.Run("plan");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain(message, StringComparison.Ordinal);
        f.Server.Writes.Count.ShouldBe(writes);
    }

    [Theory]
    [InlineData("field visibility")]
    [InlineData("field")]
    [InlineData("username")]
    [InlineData("address")]
    [InlineData("notes")]
    public async Task A_live_difference_is_named_by_the_plan_and_the_value_is_not(string difference)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var declaration = VaultwardenFixture.Declaration.Replace("username: svc,", "username: svc, notes: declared note,", StringComparison.Ordinal);
        var applied = await f.Run("apply", declaration);

        // Assert
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        using var key = f.OrganizationKey();
        f.Rewrite = (requested, body) =>
        {
            if (requested == "api/ciphers/organization-details")
            {
                foreach (var cipher in body!["data"]!.AsArray().OfType<JsonObject>())
                {
                    VaultwardenAnswers.Differ(cipher, difference, key);
                }
            }

            return body;
        };
        var result = await f.Run("plan", declaration);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.Output.ShouldContain(difference, StringComparison.Ordinal);
        result.Output.ShouldContain("PENDING", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_trashed_item_is_not_taken_for_the_declared_one()
    {
        // Arrange
        using var f = await VaultwardenFixture.Converged();

        // Act, Assert
        f.Rewrite = (requested, body) =>
        {
            if (requested == "api/ciphers/organization-details")
            {
                foreach (var cipher in body!["data"]!.AsArray().OfType<JsonObject>())
                {
                    cipher["deletedDate"] = "2020-01-01T00:00:00Z";
                }
            }

            return body;
        };
        var result = await f.Run("plan");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.Output.ShouldContain("create", StringComparison.OrdinalIgnoreCase);
    }
}
