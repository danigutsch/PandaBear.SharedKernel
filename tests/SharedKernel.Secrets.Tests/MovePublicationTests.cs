namespace SharedKernel.Secrets.Tests;

/// <summary>Exercises the file and directory names that exist during exclusive move and rollback.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class MovePublicationTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_new_destination_is_preserved_and_the_original_can_always_be_recovered(bool replaceSource)
    {
        // Arrange
        using var root = new TemporaryDirectory();
        const string source = "first.age";
        const string target = "second.age";
        string before = Path.Join(root.Path, source);
        string after = Path.Join(root.Path, target);
        string pending = before + ".moving";
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(before, "captured", token);
        using var directory = MoveDirectory.Open(root.Path, source);

        // Act
        var error = await Record.ExceptionAsync(() => directory.RenameChecked(source, directory, target, async _ =>
        {
            await File.WriteAllTextAsync(after, "other destination", token);
            if (replaceSource)
            {
                await File.WriteAllTextAsync(before, "new source", token);
            }
        }));

        // Assert
        error.ShouldNotBeNull();
        string destination = await File.ReadAllTextAsync(after, token);
        string sourceContent = await File.ReadAllTextAsync(before, token);
        destination.ShouldBe("other destination");
        sourceContent.ShouldBe(replaceSource ? "new source" : "captured");
        File.Exists(pending).ShouldBe(replaceSource);
        if (replaceSource)
        {
            error.Message.ShouldContain("first.age.moving", StringComparison.Ordinal);
            string recovered = await File.ReadAllTextAsync(pending, token);
            recovered.ShouldBe("captured");
        }
    }
}
