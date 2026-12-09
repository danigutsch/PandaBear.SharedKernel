using System.Runtime.Versioning;
using static SharedKernel.Inventory.Tool.Tests.Component.SecretsDocDeclarations;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the registry reference: the declared layout renders the registry between two marker lines, only those lines change, and a stale or malformed input fails closed.</summary>
public sealed class SecretsDocTests
{
    [Fact]
    public async Task Generate_renders_the_declared_layout_between_the_markers_and_leaves_every_other_line_alone()
    {
        using var f = Site();
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("docs/runbook.md: registry reference re-rendered", StringComparison.Ordinal);
        f.Read("docs/runbook.md").ReplaceLineEndings("\n").ShouldBe($"# Runbook\n\nBefore.\n\n{Rendered.ReplaceLineEndings("\n")}\n\nAfter.\n");
    }

    [Fact]
    public async Task A_second_generate_changes_nothing_and_verify_agrees()
    {
        using var f = Site();
        await f.Run("doc generate", Declaration);
        var written = f.Read("docs/runbook.md");
        var again = await f.Run("doc generate", Declaration);
        again.ExitCode.ShouldBe(0);
        again.Output.ShouldContain("already current", StringComparison.Ordinal);
        (await f.Run("doc verify", Declaration)).ExitCode.ShouldBe(0);
        f.Read("docs/runbook.md").ShouldBe(written);
    }

    [Fact]
    public async Task Verify_fails_on_a_stale_block_names_the_document_and_writes_nothing()
    {
        using var f = Site();
        var before = f.Read("docs/runbook.md");
        var result = await f.Run("doc verify", Declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("docs/runbook.md: registry reference is stale", StringComparison.Ordinal);
        f.Read("docs/runbook.md").ShouldBe(before);
    }

    [Fact]
    public async Task A_change_to_the_registry_makes_the_block_stale_until_it_is_generated_again()
    {
        using var f = Site();
        await f.Run("doc generate", Declaration);
        f.Write("registry.yml", Registry.Replace("origin: external", "origin: vendor", StringComparison.Ordinal));
        (await f.Run("doc verify", Declaration)).ExitCode.ShouldBe(1);
        (await f.Run("doc generate", Declaration)).ExitCode.ShouldBe(0);
        f.Read("docs/runbook.md").ShouldContain("| vendor |", StringComparison.Ordinal);
        (await f.Run("doc verify", Declaration)).ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_document_with_windows_line_endings_keeps_them_and_a_missing_final_newline()
    {
        using var f = Site(Runbook().Replace("\n", "\r\n", StringComparison.Ordinal).TrimEnd('\r', '\n'));
        (await f.Run("doc generate", Declaration)).ExitCode.ShouldBe(0);
        var text = f.Read("docs/runbook.md");
        text.ShouldContain("\r\n### Stored secrets", StringComparison.Ordinal);
        text.Replace("\r\n", "", StringComparison.Ordinal).ShouldNotContain('\n');
        text.ShouldEndWith("After.", StringComparison.Ordinal);
        (await f.Run("doc verify", Declaration)).ExitCode.ShouldBe(0);
    }

    [Theory]
    [InlineData("no markers here\n")]
    [InlineData("<!-- BEGIN GENERATED registry (example) -->\nx\n")]
    [InlineData("<!-- END GENERATED registry -->\nx\n<!-- BEGIN GENERATED registry (example) -->\n")]
    [InlineData("<!-- BEGIN GENERATED registry (example) -->\n<!-- BEGIN GENERATED registry (example) -->\n<!-- END GENERATED registry -->\n")]
    [InlineData("<!-- BEGIN GENERATED registry (example) -->\n<!-- END GENERATED registry -->\n<!-- END GENERATED registry -->\n")]
    public async Task Markers_that_are_missing_repeated_or_reversed_fail_and_the_document_is_not_touched(string runbook)
    {
        ArgumentNullException.ThrowIfNull(runbook);
        using var f = Site(runbook);
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Registry reference failed: ", StringComparison.Ordinal);
        f.Read("docs/runbook.md").ShouldBe(runbook);
    }

    [Theory]
    [InlineData("stored: []\nunstored: []\n", 0)]
    [InlineData("stored: []\n", 1)]
    [InlineData("stored: not-a-list\nunstored: []\n", 1)]
    [InlineData("stored:\n  - file: a.sops.yml\nunstored: []\n", 1)]
    [InlineData("stored:\n  - key: [a, b]\nunstored: []\n", 1)]
    [InlineData("base: &base\n  origin: repo\nstored:\n  - key: a\n    <<: *base\nunstored: []\n", 1)]
    [InlineData("stored:\n  - key: !!str a\nunstored: []\n", 1)]
    [InlineData("- a\n- b\n", 1)]
    public async Task A_registry_that_cannot_be_rendered_faithfully_fails_instead_of_dropping_what_it_cannot_read(string registry, int exitCode)
    {
        using var f = Site(registry: registry);
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(exitCode, result.Output);
    }

    [Fact]
    public async Task A_missing_registry_or_document_fails_without_naming_a_path()
    {
        using var f = new SecretsFixture();
        f.Write("docs/runbook.md", Runbook());
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("The file does not exist.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("document:\n  registry: r.yml\n  target: r.yml\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: A\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables: []\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns: []\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n          flags:\n            - text: x\n              when:\n                truthy: k\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          flags:\n            - text: \"{broken\"\n              when:\n                truthy: k\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          flags:\n            - text: x\n              when:\n                ref: nothing\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          flags:\n            - text: x\n              when:\n                truthy: k\n                notFalse: k\n")]
    [InlineData("document:\n  registry: ../r.yml\n  target: t.md\n  begin: A\n  end: B\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n")]
    [InlineData("document:\n  registry: r.yml\n  target: t.md\n  begin: A\n  end: B\n  preamble: [\"B\"]\n  tables:\n    - list: l\n      heading: H\n      columns:\n        - header: K\n          field: k\n")]
    public async Task An_invalid_document_declaration_fails_before_any_file_is_read(string body)
    {
        using var f = new SecretsFixture();
        var result = await f.Run("doc generate", "version: 1\n" + body);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_registry_value_that_is_not_text_fails_without_echoing_it()
    {
        using var f = Site(registry: "stored:\n  - key: a\n    origin:\n      nested: private-text\nunstored: []\n");
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("stored[0] column Origin is not a single value.", StringComparison.Ordinal);
        result.Output.ShouldNotContain("private-text", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_declaration_is_needed_for_doc_and_the_files_alone_do_not_render()
    {
        using var f = Site();
        var result = await f.Run("doc verify", "version: 1\nfiles:\n  suffixes: [.sops.yml]\n");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("no document section", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Without_a_preamble_or_an_empty_marker_the_block_has_no_preamble_and_an_empty_flag_cell_is_a_dash()
    {
        using var f = Site("x\nBEGIN\nold\nEND\ny\n", "items:\n  - name: a\n");
        var declaration = Small(string.Empty, "      heading: \"## Items\"\n      columns:\n        - header: Name\n          field: name\n        - header: Flags\n          flags:\n            - text: set\n              when:\n                truthy: set\n");
        (await f.Run("doc generate", declaration)).ExitCode.ShouldBe(0);
        f.Read("docs/runbook.md").ReplaceLineEndings("\n").ShouldBe("x\nBEGIN\n\n## Items (1)\n\n| Name | Flags |\n|---|---|\n| a | - |\n\nEND\ny\n");
    }

    [Fact]
    public async Task Truth_is_judged_the_way_a_registry_writer_means_it()
    {
        using var f = Site("BEGIN\nEND\n", """
            items:
              - name: a
                tags: [x]
                flag: "yes"
              - name: b
                tags: []
                flag: ""
                printable: False
              - name: c
                tags: {k: v}
                flag: no
              - name: d
                tags: {}
                flag: 0
                printable: "false"
              - name: e
                flag: null
                rotation: scalar
              - name: ~
                printable: FALSE
                flag: ~
              - name: g
                printable: no
            """);
        var declaration = Small(string.Empty, """
                  heading: "## Items"
                  counts:
                    - label: tagged
                      when: {truthy: tags}
                    - label: flagged
                      when: {truthy: flag}
                    - label: allowed
                      when: {notFalse: printable}
                    - label: nested
                      when: {truthy: rotation.coupled}
                  columns:
                    - header: Name
                      field: name
            """.Replace("\n        ", "\n      ", StringComparison.Ordinal));
        (await f.Run("doc generate", declaration)).ExitCode.ShouldBe(0);
        f.Read("docs/runbook.md").ShouldContain("## Items (7: 2 tagged, 1 flagged, 4 allowed, 0 nested)", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("conditions: [a]")]
    [InlineData("conditions:\n        a:\n          all: []")]
    [InlineData("conditions:\n        a:\n          truthy: x\n        a:\n          truthy: y")]
    [InlineData("conditions:\n        a:\n          truthy: \"bad path!\"")]
    public async Task A_condition_that_is_not_a_named_mapping_of_valid_conditions_is_refused(string conditions)
    {
        using var f = Site();
        var declaration = Small(string.Empty, $"      heading: H\n      {conditions}\n      columns:\n        - header: K\n          field: k\n");
        var result = await f.Run("doc generate", declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\" BEGIN\"", "")]
    [InlineData("BEGIN", "  preamble:\n    - nested: mapping\n")]
    [InlineData("BEGIN", "  preamble:\n    - \"a\\u0001b\"\n")]
    [InlineData("BEGIN", "  preamble:\n    - !!str tagged\n")]
    [InlineData("BEGIN", "  preamble:\n    - \"END\"\n")]
    public async Task A_marker_with_white_space_or_a_preamble_line_that_is_not_one_line_of_text_is_refused(string begin, string settings)
    {
        using var f = Site();
        var declaration = Small(settings, "      heading: H\n      columns:\n        - header: K\n          field: k\n", begin);
        var result = await f.Run("doc generate", declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("x}")]
    [InlineData("{open")]
    [InlineData("{bad path}")]
    public async Task A_flag_text_with_a_stray_brace_or_a_placeholder_that_names_no_field_is_refused(string text)
    {
        using var f = Site();
        var declaration = Small(string.Empty, $"      heading: H\n      columns:\n        - header: K\n          flags:\n            - text: \"{text}\"\n              when:\n                truthy: k\n");
        var result = await f.Run("doc generate", declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Invalid secrets declaration", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(CanDeny), Skip = "A directory cannot be made unwritable on Windows or for a privileged process.")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_document_that_cannot_be_replaced_fails_without_a_path_and_is_left_as_it_was()
    {
        using var f = Site();
        using var locked = new ReadOnlyDirectory(Path.Join(f.Directory, "docs"));
        var result = await f.Run("doc generate", Declaration);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Registry reference failed: access was denied.", StringComparison.Ordinal);
    }

    /// <summary>Gets whether a directory can be made unwritable for this process.</summary>
    public static bool CanDeny => !OperatingSystem.IsWindows() && !Environment.IsPrivilegedProcess;
}
