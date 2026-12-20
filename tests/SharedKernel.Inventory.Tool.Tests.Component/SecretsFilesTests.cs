using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that the store check asks sops about every declared store, fails closed on anything it cannot prove, and never repeats what sops printed.</summary>
public sealed class SecretsFilesTests
{
    private const string Declaration = """
        version: 1
        files:
          suffixes: [.sops.yml, .sops.yaml]
          exclude: [.sops.yaml]
        """;

    private const string Leak = "hunter2-fixture-value";

    [Fact]
    public async Task Every_store_that_sops_calls_encrypted_passes_and_each_is_handed_to_sops_with_the_input_type_pinned()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("inventory/users.sops.yml", "x");
        f.Write("secrets/offline.sops.yaml", "x");
        f.Write(".sops.yaml", "creation_rules: []");
        f.Write("notes.yml", "x");

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK inventory/users.sops.yml: sops reports the file encrypted", StringComparison.Ordinal);
        result.Output.ShouldContain("OK secrets/offline.sops.yaml", StringComparison.Ordinal);
        result.Output.ShouldContain("2 store(s) asked, all proven encrypted.", StringComparison.Ordinal);
        f.Sops.Starts.Count.ShouldBe(2);
        var start = f.Sops.Starts[0];
        start.ArgumentList.Take(3).ShouldBe(["filestatus", "--input-type", "yaml"]);
        Path.IsPathFullyQualified(start.ArgumentList[^1]).ShouldBeTrue();
    }

    [Fact]
    public async Task A_store_that_sops_calls_plaintext_fails_by_name_and_the_others_still_pass()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Write("b.sops.yml", "x");
        f.Sops.Answer("a.sops.yml", 0, "{\"encrypted\":false}");

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("FAIL a.sops.yml: sops reports this file is NOT encrypted", StringComparison.Ordinal);
        result.Output.ShouldContain("OK b.sops.yml", StringComparison.Ordinal);
        result.Output.ShouldContain("not all proven encrypted", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("{\"encrypted\":\"true\"}")]
    [InlineData("{\"encrypted\":true,\"extra\":1}")]
    [InlineData("[true]")]
    public async Task An_answer_that_is_not_exactly_an_encrypted_flag_is_never_read_as_encrypted(string answer)
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Sops.Answer("a.sops.yml", 0, answer);

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN a.sops.yml: sops answered something other than an encrypted flag", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_store_that_sops_refuses_to_load_fails_and_nothing_sops_printed_is_repeated()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Sops.Answer("a.sops.yml", 1, Leak, $"yaml: cannot unmarshal `{Leak}` into the store");

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN a.sops.yml: sops could not read the file (exit status 1)", StringComparison.Ordinal);
        result.Output.ShouldNotContain(Leak, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_sops_fails_loudly_and_asks_nothing()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Sops.Present = false;

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("sops was not found on PATH", StringComparison.Ordinal);
        f.Sops.Starts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_sops_that_cannot_start_leaves_the_store_unproven()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Sops.Crashes = true;

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN a.sops.yml: sops could not be run", StringComparison.Ordinal);
        result.Output.ShouldNotContain("private start failure", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sweep_that_finds_nothing_is_a_failure_and_never_reaches_sops()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write(".sops.yaml", "creation_rules: []");

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("no store was found", StringComparison.Ordinal);
        f.Sops.Starts.ShouldBeEmpty();
    }

    [Fact]
    public async Task No_age_key_variable_reaches_sops()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        using var scope = new EnvironmentScope("SOPS_AGE_KEY", "SOPS_AGE_KEY_FILE", "SOPS_AGE_KEY_CMD", "SOPS_AGE_SSH_PRIVATE_KEY_FILE");
        scope.SetAll("fixture-value");

        // Act, Assert
        (await f.Run("files verify", Declaration)).ExitCode.ShouldBe(0);
        f.Sops.Starts.ShouldHaveSingleItem().Environment.Keys.Intersect(scope.Names, StringComparer.OrdinalIgnoreCase).ShouldBeEmpty();
    }

    [Fact]
    public async Task Roots_skips_and_optional_roots_decide_what_is_searched()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("inventory/a.sops.yml", "x");
        f.Write("inventory/node_modules/b.sops.yml", "x");
        f.Write("elsewhere/c.sops.yml", "x");
        const string declaration = """
            version: 1
            files:
              roots: [inventory]
              optionalRoots: [local, missing/too]
              suffixes: [.sops.yml]
              skip: [node_modules]
            """;
        f.Write("local/d.sops.yml", "x");

        // Act
        var result = await f.Run("files verify", declaration);

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("OK inventory/a.sops.yml", StringComparison.Ordinal);
        result.Output.ShouldContain("OK local/d.sops.yml", StringComparison.Ordinal);
        result.Output.ShouldNotContain("node_modules", StringComparison.Ordinal);
        result.Output.ShouldNotContain("elsewhere", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_required_root_that_does_not_exist_fails_even_when_another_root_has_stores()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("inventory/a.sops.yml", "x");

        // Act
        var result = await f.Run("files verify", Declaration.Replace("files:", "files:\n  roots: [inventory, secrets]", StringComparison.Ordinal));

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN secrets: the declared root does not exist", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_symbolic_link_to_a_store_or_a_directory_is_reported_rather_than_followed()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("real/a.sops.yml", "x");
        Directory.CreateDirectory(Path.Join(f.Directory, "tree"));
        File.CreateSymbolicLink(Path.Join(f.Directory, "tree", "b.sops.yml"), Path.Join(f.Directory, "real", "a.sops.yml"));
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "linked"), Path.Join(f.Directory, "real"));

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN tree/b.sops.yml: a symbolic link is not followed", StringComparison.Ordinal);
        result.Output.ShouldContain("UNPROVEN linked: a symbolic link to a directory is not followed", StringComparison.Ordinal);
        result.Output.ShouldContain("OK real/a.sops.yml", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_with_only_optional_roots_searches_only_those()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("local/a.sops.yml", "x");
        f.Write("elsewhere/b.sops.yml", "x");

        // Act
        var result = await f.Run("files verify", "version: 1\nfiles:\n  optionalRoots: [local]\n  suffixes: [.sops.yml]\n");

        // Assert
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("1 store(s) asked", StringComparison.Ordinal);
    }

    [UnixFact]
    public async Task A_declared_root_that_is_a_symbolic_link_is_reported_rather_than_searched()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("real/a.sops.yml", "x");
        f.Write("plain/b.sops.yml", "x");
        Directory.CreateSymbolicLink(Path.Join(f.Directory, "linked"), Path.Join(f.Directory, "real"));

        // Act
        var result = await f.Run("files verify", "version: 1\nfiles:\n  roots: [linked, plain]\n  suffixes: [.sops.yml]\n");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN linked: the declared root is a symbolic link, which is not followed", StringComparison.Ordinal);
        result.Output.ShouldContain("OK plain/b.sops.yml", StringComparison.Ordinal);
    }

    [UnprivilegedUnixFact]
    [UnsupportedOSPlatform("windows")]
    public async Task A_directory_that_cannot_be_read_is_reported_and_its_siblings_are_still_asked()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("open/a.sops.yml", "x");
        f.Write("closed/b.sops.yml", "x");
        using var locked = new ReadOnlyDirectory(Path.Join(f.Directory, "closed"), UnixFileMode.None);

        // Act
        var result = await f.Run("files verify", Declaration);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("UNPROVEN closed: the directory cannot be read", StringComparison.Ordinal);
        result.Output.ShouldContain("OK open/a.sops.yml", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  skip: [..]")]
    [InlineData("files:\n  suffixes: []")]
    [InlineData("files:\n  suffixes: [sops.yml]")]
    [InlineData("files:\n  suffixes: [.a/b]")]
    [InlineData("files:\n  suffixes: [.sops.yml, .sops.yml]")]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  inputType: toml")]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  roots: [../outside]")]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  roots: [a]\n  optionalRoots: [a]")]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  skip: [a/b]")]
    [InlineData("files:\n  suffixes: [.sops.yml]\n  surprise: 1")]
    [InlineData("document: {}")]
    [InlineData("")]
    public async Task An_invalid_declaration_fails_before_anything_is_searched_or_asked(string body)
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");

        // Act
        var result = await f.Run("files verify", "version: 1\n" + body);

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
        f.Sops.Starts.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_declaration_that_is_not_utf8_or_cannot_be_read_is_refused_without_a_path()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.WriteBytes("bad.yml", [0xFF, 0xFE, 0x00, 0xC3, 0x28]);

        // Act
        var result = await f.Run("files verify", "version: 1\nfiles:\n  suffixes: [.sops.yml]\n", declarationPath: "bad.yml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
        f.Sops.Starts.ShouldBeEmpty();
    }

    [UnprivilegedUnixFact]
    public async Task A_declaration_that_access_denies_is_refused_without_a_path()
    {
        // Arrange
        using var f = new SecretsFixture();
        f.Write("a.sops.yml", "x");
        f.Write("locked.yml", "version: 1\n");
        using var locked = new UnreadableFile(Path.Join(f.Directory, "locked.yml"));

        // Act
        var result = await f.Run("files verify", "x", declarationPath: "locked.yml");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid secrets declaration.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declaration_without_a_files_section_or_a_file_proves_nothing()
    {
        // Arrange
        using var f = new SecretsFixture();

        // Act
        var onlyDocument = await f.Run("files verify", "version: 1\ndocument:\n  registry: r.yml\n  target: t.md\n  begin: B\n  end: E\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n");

        // Assert
        onlyDocument.ExitCode.ShouldBe(2);
        onlyDocument.Output.ShouldContain("no files section", StringComparison.Ordinal);
        (await f.Run("files verify", string.Empty, missing: true)).ExitCode.ShouldBe(2);
    }

    [Fact]
    public async Task The_default_command_reads_the_path_and_refuses_a_declaration_without_stores_before_asking_sops()
    {
        // Arrange
        using var f = new SecretsFixture();
        var path = Path.Join(f.Directory, "private-secrets.yml");
        await File.WriteAllTextAsync(path, Declaration, TestContext.Current.CancellationToken);
        var root = new System.CommandLine.RootCommand { SecretsHygieneCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();

        // Act
        var result = await root.Parse(["secrets", "files", "verify", "--site", path]).InvokeAsync(
            new System.CommandLine.InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);

        // Assert
        result.ShouldBe(2);
        error.ToString().ShouldContain("no store was found", StringComparison.Ordinal);
    }
}
