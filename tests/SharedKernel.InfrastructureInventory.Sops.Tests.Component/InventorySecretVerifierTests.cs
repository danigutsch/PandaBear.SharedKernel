using SharedKernel.Results;
using SharedKernel.Testing;
using static SharedKernel.InfrastructureInventory.Sops.Tests.Component.SopsInventoryFixture;

namespace SharedKernel.InfrastructureInventory.Sops.Tests.Component;

/// <summary>Checks read-only verification against SOPS ciphertext made for throwaway public recipients.</summary>
public sealed class InventorySecretVerifierTests
{
    private const string First = "age1s6ljywnmxkxndew9qztcjgfa3lsqfwe0rec66a9jjugzuxaagg3sgumkyf";
    private const string Second = "age1pz4srxz4yn6h4puyx9mgzk63pn4tuhyla67rrglluyqjnlhyz5sqx2vc4h";
    private const string Third = "age1dquc283cn3pehdzu8pyk68ucd4eq5x6d9ru5qj67zdd7pq7gkdeq5raw4x";

    [Fact]
    public async Task Verifies_a_two_admin_fixture_without_an_identity()
    {
        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), Path.Join(AppContext.BaseDirectory, "Fixtures"), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Rejects_two_admin_shares_when_neither_admin_can_recover_the_file_independently()
    {
        // Arrange
        // WHY: SOPS produced this fixture with a threshold of two and one existing test admin in each key group.
        using var root = new TemporaryDirectory();
        File.Copy(Path.Join(AppContext.BaseDirectory, "Fixtures", "shared-quorum.sops.yaml"), Path.Join(root.Path, FileName));

        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), root.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["secrets[0].path"]);
    }

    [Fact]
    public async Task Direct_recipient_file_reads_keep_the_ciphertext_size_limit()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, FileName);
        using (var stream = File.Create(path))
        {
            stream.SetLength((16L * 1024 * 1024) + 1);
        }

        // Act
        var result = await Secrets.SopsFileReader.ReadDirectAgeRecipients(path, TestContext.Current.CancellationToken);

        // Assert
        result.IsFailure.ShouldBeTrue();
        result.ErrorDetails.ShouldNotBeNull().Detail.ShouldContain("16 MiB", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Rejects_a_different_recipient_set_even_with_the_same_admin_count()
    {
        // Act
        var result = await InventorySecretVerifier.Verify(Site(Third, First), Path.Join(AppContext.BaseDirectory, "Fixtures"), TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["secrets[0].path"]);
    }

    [Fact]
    public async Task Rejects_a_missing_ciphertext_file()
    {
        // Arrange
        using var root = new TemporaryDirectory();

        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), root.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["secrets[0].path"]);
    }

    [UnixFact]
    public async Task Rejects_a_symlink_to_valid_ciphertext()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        File.CreateSymbolicLink(Path.Join(root.Path, FileName), Path.Join(AppContext.BaseDirectory, "Fixtures", FileName));

        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), root.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["secrets[0].path"]);
    }

    [Fact]
    public async Task Single_admin_shared_policy_fails_before_reading_any_file()
    {
        // Arrange
        using var root = new TemporaryDirectory();

        // Act
        var result = await InventorySecretVerifier.Verify(Site(First), root.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["recipientGroups[0].admins"]);
    }

    [Fact]
    public async Task Reports_unreadable_metadata_without_echoing_file_values()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        await File.WriteAllTextAsync(Path.Join(root.Path, FileName), "example: content-marker", TestContext.Current.CancellationToken);

        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), root.Path, TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors()["secrets[0].path"].ShouldBe(["Cannot read valid SOPS recipient metadata from the file."]);
    }

    [Fact]
    public async Task Refuses_a_relative_checkout_root()
    {
        // Act
        var result = await InventorySecretVerifier.Verify(Site(First, Second), "relative", TestContext.Current.CancellationToken);

        // Assert
        result.ValidationErrors().Keys.ShouldBe(["root"]);
    }
}
