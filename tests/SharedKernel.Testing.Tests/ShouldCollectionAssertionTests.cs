namespace SharedKernel.Testing.Tests;

/// <summary>Tests the collection equivalence assertion of the Should helpers.</summary>
[TestScope(TestScope.Unit)]
public sealed class ShouldCollectionAssertionTests
{
    [Fact]
    public void ShouldBeEquivalentTo_ignores_order_and_preserves_multiplicity()
    {
        // Arrange
        string[] actual = ["second", "first", "first"];

        // Act
        actual.ShouldBeEquivalentTo("first", "second", "first");

        // Assert
        actual.ShouldHaveCount(3);
    }

    [Fact]
    public void ShouldBeEquivalentTo_rejects_different_multiplicity()
    {
        // Arrange
        string[] actual = ["first"];

        // Act
        var exception = ShouldAssertionExtensions.ShouldThrow<Xunit.Sdk.EquivalentException>(() => actual.ShouldBeEquivalentTo("first", "first"));

        // Assert
        exception.Message.ShouldNotBeEmpty();
    }

}
