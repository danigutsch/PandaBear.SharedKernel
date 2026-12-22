using static SharedKernel.Inventory.Tool.Tests.Component.ImagesDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves where image references are found: compose files and trees, catalogs, variables and Containerfiles, and which YAML features the in-house reader cannot read.</summary>
public sealed class ImagePinSourcesTests
{
    [Fact]
    public async Task Every_declared_shape_is_read_and_each_reference_is_judged_where_it_is_written()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/a/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        f.Write("compose/b/inner/compose.yaml", Compose($"api={Pinned("api", "2.0.0", 'b')}"));
        f.Write("compose/b/inner/ignored.yaml", Compose("api=latest"));
        f.Write("catalog.yml", $"apps:\n  - name: dns\n    values:\n      image:\n        repository: registry.example.test/team/dns\n        tag: \"3.4.5@{Digest('c')}\"\n");
        f.Write("vars.yml", $"standby_web_image: {Pinned("web", "1.2.3", 'a')}\nstandby_other: ignored\nunrelated_image: ignored\n");
        f.Write("Containerfile", $"# base\nFROM --platform=linux/amd64 registry.example.test/team/base:4.5.6@{Digest('d')} AS build\nFROM scratch\nFROM build\nFROM registry.example.test/team/run:7.8.9@{Digest('e')}\n");
        var sources = "    - kind: composeTree\n      directory: compose\n    - kind: catalog\n      file: catalog.yml\n    - kind: variables\n      file: vars.yml\n      prefix: standby_\n    - kind: containerfile\n      file: Containerfile";

        // Act
        var result = await f.Run("pins verify", Pins(sources), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        var passes = result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        passes.ShouldBe(
        [
            "OK compose/a/compose.yaml:4 registry.example.test/team/web:1.2.3 is pinned (the registry was not asked)",
            "OK compose/b/inner/compose.yaml:4 registry.example.test/team/api:2.0.0 is pinned (the registry was not asked)",
            "OK catalog.yml:6 registry.example.test/team/dns:3.4.5 is pinned (the registry was not asked)",
            "OK vars.yml:1 registry.example.test/team/web:1.2.3 is pinned (the registry was not asked)",
            "OK Containerfile:2 registry.example.test/team/base:4.5.6 is pinned (the registry was not asked)",
            "OK Containerfile:5 registry.example.test/team/run:7.8.9 is pinned (the registry was not asked)"
        ]);
    }

    [Fact]
    public async Task A_tree_without_a_compose_file_proves_nothing()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/a/readme.txt", "x");

        // Act
        var result = await f.Run("pins verify", Pins("    - kind: composeTree\n      directory: compose"), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("compose: no compose.yaml found", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_alias_is_read_but_a_merge_key_a_tag_and_a_second_document_are_reported_by_name()
    {
        // Arrange
        using var f = new ImagesFixture();
        var pinned = Pinned("web", "1.2.3", 'a');
        f.Write("alias.yaml", $"services:\n  web:\n    image: {pinned}\n    environment: &env\n      A: {Secret}\n  worker:\n    image: {pinned}\n    environment: *env\n");
        f.Write("merge.yaml", $"x-base: &base\n  restart: always\nservices:\n  web:\n    <<: *base\n    image: {pinned}\n");
        f.Write("tagged.yaml", $"services:\n  web:\n    image: {pinned}\n    command: !reset []\n");
        f.Write("multi.yaml", $"services:\n  web:\n    image: {pinned}\n---\nservices: {{}}\n");

        // Act, Assert
        var aliased = await f.Run("pins verify", Pins(ComposeSource("alias.yaml")), "--offline");
        aliased.ShouldNotLeakSecrets();
        aliased.ExitCode.ShouldBe(0);
        var merge = await f.Run("pins verify", Pins(ComposeSource("merge.yaml")), "--offline");
        merge.ShouldNotLeakSecrets();
        merge.Output.ShouldContain("merge.yaml: the file cannot be read. The file uses a YAML merge key (<<), which the in-house reader leaves unresolved.", StringComparison.Ordinal);
        var tagged = await f.Run("pins verify", Pins(ComposeSource("tagged.yaml")), "--offline");
        tagged.ShouldNotLeakSecrets();
        tagged.Output.ShouldContain("uses an explicit YAML tag", StringComparison.Ordinal);
        var multiDocument = await f.Run("pins verify", Pins(ComposeSource("multi.yaml")), "--offline");
        multiDocument.ShouldNotLeakSecrets();
        multiDocument.Output.ShouldContain("Expected a single complete YAML document.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_file_that_is_a_symbolic_link_or_sits_under_one_is_not_followed_and_fails()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("real/compose.yaml", Compose($"web={Pinned("web", "1.2.3", 'a')}"));
        File.CreateSymbolicLink(Path.Join(f.Directory, "linked.yaml"), Path.Join(f.Directory, "real", "compose.yaml"));
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "tree"), Path.Join(f.Directory, "real"));

        // Act
        var file = await f.Run("pins verify", Pins(ComposeSource("linked.yaml")), "--offline");

        // Assert
        file.ShouldNotLeakSecrets();
        file.ExitCode.ShouldBe(2);
        file.Output.ShouldContain("linked.yaml: the file cannot be read.", StringComparison.Ordinal);
        var tree = await f.Run("pins verify", Pins("    - kind: composeTree\n      directory: tree"), "--offline");
        tree.ShouldNotLeakSecrets();
        tree.ExitCode.ShouldBe(2);
        tree.Output.ShouldContain("tree: the source cannot be listed. A symbolic link is not followed.", StringComparison.Ordinal);
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "real", "inner"), Path.Join(f.Directory, "real"));
        var nested = await f.Run("pins verify", Pins("    - kind: composeTree\n      directory: real"), "--offline");
        nested.ShouldNotLeakSecrets();
        nested.Output.ShouldContain("real: the source cannot be listed. real/inner is a symbolic link.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_source_larger_than_one_mebibyte_is_refused()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("big.yaml", "# " + new string('x', 1_048_600) + "\nservices: {}\n");

        // Act
        var result = await f.Run("pins verify", Pins(ComposeSource("big.yaml")), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The file is larger than 1 MiB.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("python", "python", "")]
    [InlineData("python:3.12.1", "python", "3.12.1")]
    [InlineData("localhost:5000/team/app", "localhost:5000/team/app", "")]
    [InlineData("localhost:5000/team/app:1.2.3", "localhost:5000/team/app", "1.2.3")]
    public void A_reference_is_split_into_repository_and_tag_with_a_registry_port_never_taken_for_a_tag(string reference, string repository, string tag)
    {
        // Act
        var split = ImageName.SplitReference(reference);

        // Assert
        split.Repository.ShouldBe(repository);
        split.Tag.ShouldBe(tag);
    }

    [Fact]
    public async Task A_catalog_and_variables_with_other_key_names_are_read_as_declared_and_default_names_are_not_assumed()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("catalog.yml", $"things:\n  - img:\n      repo: registry.example.test/team/dns\n      version: \"3.4.5@{Digest('c')}\"\n  - img:\n      repository: registry.example.test/team/ignored\n      tag: latest\n");
        f.Write("vars.yml", $"base_web_container: {Pinned("web", "1.2.3", 'a')}\nbase_web_image: latest\n");
        var sources = "    - kind: catalog\n      file: catalog.yml\n      repositoryKey: repo\n      tagKey: version\n    - kind: variables\n      file: vars.yml\n      prefix: base_\n      suffix: container";

        // Act
        var result = await f.Run("pins verify", Pins(sources), "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length.ShouldBe(2);
        result.Output.ShouldNotContain("ignored", StringComparison.Ordinal);
    }
}
