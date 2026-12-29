namespace SharedKernel.RepoConfig.Tool.Tests.Component;

/// <summary>The one test that <see cref="BaselineJsonMarkerTests"/> runs in a child test application.</summary>
public sealed class BaselineJsonMarkerProbeTests
{
    [Fact]
    public void A_test_runs()
    {
        // Arrange
        const int expected = 2;

        // Act
        var actual = 1 + 1;

        // Assert
        actual.ShouldBe(expected);
    }
}
