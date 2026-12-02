using System.Text;

namespace SharedKernel.Secrets.Tests;

/// <summary>Checks that publication and its cleanup stay relative to the retained directory.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class ReviewedDirectoryTests
{
    [Fact]
    public async Task A_new_directory_at_the_old_path_does_not_redirect_the_captured_publication()
    {
        if (OperatingSystem.IsWindows())
        {
            return; // Windows denies the directory rename, exercised by the creation-rule entry test.
        }

        using var root = new TemporaryDirectory();
        string working = Path.Join(root.Path, "working");
        string moved = Path.Join(root.Path, "prior");
        Directory.CreateDirectory(working);
        var token = TestContext.Current.CancellationToken;
        await File.WriteAllTextAsync(Path.Join(working, "document.age"), "original", token);
        using var held = MoveDirectory.Open(root.Path, "working/document.age");
        Directory.Move(working, moved);
        Directory.CreateDirectory(working);
        await File.WriteAllTextAsync(Path.Join(working, "document.age"), "original", token);

        await held.ReplaceReviewed("document.age", Encoding.UTF8.GetBytes("original"), "saved", token);

        string reviewed = await File.ReadAllTextAsync(Path.Join(moved, "document.age"), token);
        string incoming = await File.ReadAllTextAsync(Path.Join(working, "document.age"), token);
        reviewed.ShouldBe("saved");
        incoming.ShouldBe("original");
        Directory.EnumerateFiles(moved).ShouldHaveSingleItem();
        Directory.EnumerateFiles(working).ShouldHaveSingleItem();
    }
}
