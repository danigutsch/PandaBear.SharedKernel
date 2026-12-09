namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a missing library is created, that a library of another type or folder is reported and left for a person, and that undeclared libraries are not judged.</summary>
public sealed class JellyfinLibraryTests
{
    [Fact]
    public async Task A_missing_library_is_created_with_its_declared_type_and_folder()
    {
        using var f = new JellyfinFixture();
        f.Converge();
        f.Server.ClearLibraries();
        (await f.Run("plan")).Output.ShouldContain("PENDING library Films: missing, declared at /media/Films", StringComparison.Ordinal);
        var result = await f.Run("apply");
        result.ExitCode.ShouldBe(0, result.Output);
        var write = f.Server.Writes.ShouldHaveSingleItem();
        write.Path.ShouldBe("/Library/VirtualFolders?name=Films&collectionType=movies&refreshLibrary=true");
        write.Body.ShouldBe("""{"LibraryOptions":{"PathInfos":[{"Path":"/media/Films"}]}}""");
        f.Server.Libraries.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_name_that_needs_escaping_is_sent_escaped()
    {
        using var f = new JellyfinFixture();
        f.Converge();
        f.Server.ClearLibraries();
        var data = JellyfinFixture.Declaration.Replace("name: Films", "name: 'Home & Away'", StringComparison.Ordinal);
        (await f.Run("apply", data)).ExitCode.ShouldBe(0);
        f.Server.Writes.ShouldHaveSingleItem().Path.ShouldContain("name=Home%20%26%20Away&", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("music", "/media/Films", "type is music, declared movies")]
    [InlineData("movies", "/media/Elsewhere", "/media/Films is not one of its folders")]
    public async Task A_library_of_another_type_or_folder_is_reported_and_apply_changes_nothing(string type, string location, string expected)
    {
        using var f = new JellyfinFixture();
        f.Converge();
        f.Server.ClearLibraries();
        f.Server.AddLibrary("Films", type, location);
        var plan = await f.Run("plan");
        plan.ExitCode.ShouldBe(0);
        plan.Output.ShouldContain(expected, StringComparison.Ordinal);
        var apply = await f.Run("apply");
        apply.ExitCode.ShouldBe(1);
        apply.Output.ShouldContain("DRIFT library Films", StringComparison.Ordinal);
        f.Server.Writes.ShouldBeEmpty();
        f.Server.Libraries.ShouldHaveSingleItem()["CollectionType"]!.GetValue<string>().ShouldBe(type);
    }

    [Fact]
    public async Task A_library_nobody_declared_is_left_alone()
    {
        using var f = new JellyfinFixture();
        f.Converge();
        f.Server.AddLibrary("Home videos", "homevideos", "/media/Home");
        var result = await f.Run("verify");
        result.ExitCode.ShouldBe(0, result.Output);
    }
}
