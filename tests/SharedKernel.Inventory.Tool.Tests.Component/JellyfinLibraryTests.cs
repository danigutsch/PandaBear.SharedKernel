namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a missing library is created, that a library of another type or folder is reported and left for a person, and that undeclared libraries are not judged.</summary>
public sealed class JellyfinLibraryTests
{
    [Fact]
    public async Task A_missing_library_is_created_with_its_declared_type_and_folder()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.ClearLibraries();

        // Act, Assert
        var planned = await f.Run("plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldContain("PENDING library Films: missing, declared at /media/Films", StringComparison.Ordinal);
        var result = await f.Run("apply");
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        var write = f.Server.Writes.ShouldHaveSingleItem();
        write.Path.ShouldBe("/Library/VirtualFolders?name=Films&collectionType=movies&refreshLibrary=true");
        write.Body.ShouldBe("""{"LibraryOptions":{"PathInfos":[{"Path":"/media/Films"}]}}""");
        f.Server.Libraries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_name_that_needs_escaping_is_sent_escaped()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.ClearLibraries();

        // Act
        var data = JellyfinFixture.Declaration.Replace("name: Films", "name: 'Home & Away'", StringComparison.Ordinal);

        // Assert
        var applied = await f.Run("apply", data);
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Server.Writes.ShouldHaveSingleItem().Path.ShouldContain("name=Home%20%26%20Away&", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("music", "/media/Films", "type is music, declared movies")]
    [InlineData("movies", "/media/Elsewhere", "/media/Films is not one of its folders")]
    public async Task A_library_of_another_type_or_folder_is_reported_and_apply_changes_nothing(string type, string location, string expected)
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.ClearLibraries();
        f.Server.AddLibrary("Films", type, location);

        // Act
        var plan = await f.Run("plan");

        // Assert
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.ExitCode.ShouldBe(0);
        plan.Output.ShouldContain(expected, StringComparison.Ordinal);
        var apply = await f.Run("apply");
        apply.ShouldNotLeakSecrets();
        apply.ShouldNotHaveWrittenUnlessApplying();
        apply.ExitCode.ShouldBe(1);
        apply.Output.ShouldContain("DRIFT library Films", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Libraries.ShouldHaveSingleItem()["CollectionType"]!.GetValue<string>().ShouldBe(type);
    }

    [Fact]
    public async Task A_library_nobody_declared_is_left_alone()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.AddLibrary("Home videos", "homevideos", "/media/Home");

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }
}
