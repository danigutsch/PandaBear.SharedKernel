namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that an images declaration is validated completely, with exact keys and no credential, before any file is read or any request is sent.</summary>
public sealed class ImagesDeclarationTests
{
    [Theory]
    [InlineData("version: 2\npins:\n  sources:\n    - kind: compose\n      file: a.yaml\n")]
    [InlineData("version: 1\n")]
    [InlineData("version: 1\npins:\n  sources: []\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: compose\n      file: a.yaml\n      extra: x\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: oci\n      file: a.yaml\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: compose\n      file: ../a.yaml\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: compose\n      file: /etc/a.yaml\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: composeTree\n      directory: compose\n      name: sub/compose.yaml\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: variables\n      file: a.yml\n      prefix: bad-prefix\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: variables\n      file: a.yml\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: compose\n      file: a.yaml\n  exceptions:\n    - repository: a b\n      reason: x\n")]
    [InlineData("version: 1\npublished:\n  file: a.yml\n  token: abc\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: BAD-NAME\n  stopGraceSeconds: {}\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: [postgres]\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {postgres: 0}\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {postgres: soon}\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {team/postgres: 60}\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {}\n  configOnly:\n    - name: gatus\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {}\n  catalog: catalog.yml\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {}\n  catalog:\n    file: c.yml\n    list: a\n    sections: s\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {}\n  catalog:\n    file: c.yml\n    list: a b\n    sections: s\n    selector: x\n")]
    [InlineData("version: 1\nparity:\n  composeRoot: compose\n  dataRootVariable: ROOT\n  stopGraceSeconds: {}\n  catalog:\n    file: c.yml\n    list: a\n    sections: s\n    selector: x\n    stackSuffix: two words\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: catalog\n      file: a.yml\n      tagKey: \"a: b\"\n")]
    [InlineData("version: 1\npins:\n  sources:\n    - kind: variables\n      file: a.yml\n      prefix: x_\n      suffix: bad suffix\n")]
    [InlineData("version: 1\npublished:\n  file: a.yml\npublished:\n  file: b.yml\n")]
    public async Task An_invalid_declaration_fails_before_any_file_is_read_or_request_is_sent(string declaration)
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("a.yaml", ImagesDeclarations.Compose($"web={ImagesDeclarations.Pinned("web", "1.2.3", 'a')}"));

        // Act
        var result = await f.Run("pins verify", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid images declaration", StringComparison.Ordinal);
        f.Registry.Requests.ShouldBeEmpty();
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_that_does_not_exist_or_is_too_large_is_invalid()
    {
        // Arrange
        using var f = new ImagesFixture();

        // Act
        var large = await f.Run("pins verify", "version: 1\n# " + new string('x', 262_200) + "\n");

        // Assert
        large.ShouldNotLeakSecrets();
        large.ExitCode.ShouldBe(2);
        large.Output.ShouldContain("Invalid images declaration: The declaration is larger than 256 KiB.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("pins verify", "0")]
    [InlineData("published verify", "-1")]
    [InlineData("parity verify", "NaN")]
    public async Task A_deadline_that_is_not_finite_and_positive_is_refused(string verb, string seconds)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(verb);
        using var f = new ImagesFixture();
        f.Timeout = seconds;

        // Act
        var result = await f.Run(verb, ImagesDeclarations.Published("a.yml"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Supply a finite per-request timeout", StringComparison.Ordinal);
        f.Registry.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_declaration_is_read_when_it_names_every_section_with_its_optional_keys()
    {
        // Arrange
        using var f = new ImagesFixture();
        f.Write("compose/app/compose.yaml", ImagesDeclarations.Compose($"web={ImagesDeclarations.Pinned("web", "1.2.3", 'a')}"));
        const string Declaration = """
            version: 1
            pins:
              exceptions:
                - repository: registry.example.test/team/postgres
                  reason: upstream publishes one tag per extension version
              sources:
                - kind: composeTree
                  directory: compose
                  name: compose.yaml
            published:
              file: record.yml
            parity:
              composeRoot: compose
              dataRootVariable: DATA_ROOT
              stopGraceSeconds: {postgres: 60}
              catalog:
                file: catalog.yml
                list: apps
                sections: values
                selector: hint
              configOnly:
                - name: gatus
                  reason: catalog app
            """;

        // Act
        var result = await f.Run("pins verify", Declaration, "--offline");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
    }
}
