namespace SharedKernel.Forge.Tests.Unit;

/// <summary>Guards how the rules of a repository are read from its configuration file.</summary>
[Trait(TestTraitNames.CapabilityName, "Forge")]
public sealed class TrainPolicyFileTests
{
    private const string Valid = """
        {
          "version": 1,
          "remote": "origin",
          "trunk": "main",
          "candidatePrefix": "train/candidate-",
          "batchSize": 4,
          "batchWaitSeconds": 300,
          "firstTypes": ["fix"],
          "mergeStyle": "merge",
          "candidateMergeStyle": "fast-forward-only",
          "requireUpToDate": true,
          "acceptBranchless": false
        }
        """;

    [Fact]
    public async Task A_complete_file_becomes_the_policy()
    {
        // Arrange
        using var root = PolicyRoot.With(Valid);

        // Act
        var policy = await TrainPolicyFile.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        policy.ShouldBe(Rows.Policy with { FirstTypes = policy.FirstTypes });
        policy.FirstTypes.ShouldBe(["fix"]);
    }

    [Fact]
    public async Task A_batch_size_of_one_is_accepted()
    {
        // Arrange
        using var root = PolicyRoot.With(Valid.Replace("\"batchSize\": 4", "\"batchSize\": 1", StringComparison.Ordinal));

        // Act
        var policy = await TrainPolicyFile.Read(root.Path, TestContext.Current.CancellationToken);

        // Assert
        policy.BatchSize.ShouldBe(1);
    }

    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "$.version must be 1.")]
    [InlineData("\"trunk\": \"main\"", "\"trunk\": \"--upload-pack=x\"", "$.trunk must be ASCII letters")]
    [InlineData("\"batchSize\": 4", "\"batchSize\": 0", "$.batchSize must be from 1 to 32.")]
    [InlineData("\"mergeStyle\": \"merge\"", "\"mergeStyle\": \"rebase\"", "$.mergeStyle must be merge, squash or fast-forward-only.")]
    [InlineData("\"candidateMergeStyle\": \"fast-forward-only\"", "\"candidateMergeStyle\": \"squash\"", "$.candidateMergeStyle must be merge or fast-forward-only")]
    public async Task A_value_outside_the_rules_is_refused_with_its_property(string valid, string invalid, string expected)
    {
        // Arrange
        using var root = PolicyRoot.With(Valid.Replace(valid, invalid, StringComparison.Ordinal));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidDataException>(
            async () => await TrainPolicyFile.Read(root.Path, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"acceptBranchless\": false", "\"acceptBranchless\": false, \"token\": \"x\"", "$.token")]
    [InlineData(",\n  \"acceptBranchless\": false", "", "is not valid at $ ")]
    public async Task An_unknown_or_missing_property_is_refused(string valid, string invalid, string expected)
    {
        // Arrange
        using var root = PolicyRoot.With(Valid.Replace(valid, invalid, StringComparison.Ordinal));

        // Act
        var exception = await ShouldAssertionExtensions.ShouldThrow<InvalidOperationException>(
            async () => await TrainPolicyFile.Read(root.Path, TestContext.Current.CancellationToken));

        // Assert
        exception.Message.ShouldContain(expected, StringComparison.Ordinal);
    }
}
