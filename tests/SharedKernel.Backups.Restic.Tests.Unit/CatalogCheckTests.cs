namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests that the check finds where the catalog and the declared backups disagree.</summary>
[Trait(TestTraitNames.CapabilityName, "BackupCatalog")]
public sealed class CatalogCheckTests : IDisposable
{
    private readonly CatalogScenario _scenario = new();

    [Fact]
    public async Task A_catalog_that_agrees_passes()
    {
        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups.")]);
    }

    [Theory]
    [InlineData("~/images/system.iso", "The exclude *.iso leaves it out of the backup.")]
    [InlineData("~/.cache/kept/file.txt", "The exclude $HOME/.cache leaves it out of the backup.")]
    [InlineData("/srv/data", "No backup of the platform has a root that holds the path.")]
    [InlineData("/home/example2", "No backup of the platform has a root that holds the path.")]
    public async Task A_backup_entry_that_is_not_in_the_backup_fails(string path, string message)
    {
        // Arrange
        _scenario.AddLinux("Lost", path, "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("linux/Lost", BackupVerdict.Failed, message));
    }

    [Fact]
    public async Task A_backup_entry_whose_whole_content_is_left_out_fails()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "$HOME/.cache\n*.iso\n$HOME/notes/*\n");
        _scenario.Exclusions.Add(("linux", "$HOME/notes/*"));

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Notes", BackupVerdict.Failed, "The exclude $HOME/notes/* leaves it out of the backup.")]);
    }

    [Fact]
    public async Task A_windows_entry_is_hidden_without_regard_to_case()
    {
        // Arrange
        _scenario.Entries.Add("""{ "name": "Lost", "platform": "windows", "path": "c:\\users\\example\\APPDATA\\local\\TEMP\\kept", "source": "backup" }""");
        _scenario.Entries.Add("""{ "name": "Credentials", "platform": "windows", "path": "C:\\Users\\example\\Restic.env", "source": "backup" }""");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("windows/Lost", BackupVerdict.Failed, "The exclude AppData/Local/Temp leaves it out of the backup."));
        findings.ShouldContain(new BackupFinding("windows/Credentials", BackupVerdict.Failed, "The backup always leaves out its credential file."));
    }

    [Theory]
    [InlineData("""{ "name": "Keys", "platform": "linux", "path": "~/keys", "source": "excluded", "recovery": "make new ones" }""", "No exclude of the backup matches the path.")]
    [InlineData("""{ "name": "Keys", "platform": "linux", "path": "~/.cache/keys", "source": "excluded" }""", "An excluded entry needs recovery.")]
    [InlineData("""{ "name": "Keys", "platform": "linux", "path": "~/keys", "source": "declared" }""", "A declared entry needs declaration.")]
    [InlineData("""{ "name": "Keys", "platform": "linux", "path": "~/keys", "source": "declared", "declaration": "config/lost.json" }""", "The declaration config/lost.json does not exist.")]
    public async Task An_entry_without_its_evidence_fails(string entry, string message)
    {
        // Arrange
        _scenario.Entries.Add(entry);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Keys", BackupVerdict.Failed, message)]);
    }

    [SymbolicLinkFact]
    public async Task A_declaration_behind_a_link_fails()
    {
        // Arrange
        Directory.CreateSymbolicLink(Path.Join(_scenario.Root, "linked"), Path.Join(_scenario.Root, "config"));
        _scenario.AddLinux("Linked", "~/linked.json", "declared", """, "declaration": "linked/editor.json" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Linked", BackupVerdict.Failed, "The declaration linked/editor.json is reached through a link.")]);
    }

    [Fact]
    public async Task Exclusions_that_differ_from_the_backup_fail_in_both_directions()
    {
        // Arrange
        _scenario.Exclusions.Remove(("linux", "*.iso"));
        _scenario.Exclusions.Add(("linux", "*.vhdx"));
        _scenario.WindowsExcludes += """, "*.tmp" """;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            new BackupFinding("linux", BackupVerdict.Failed, "The backup leaves out *.iso, which the exclusions do not list."),
            new BackupFinding("linux", BackupVerdict.Failed, "The exclusions list *.vhdx, which no backup leaves out."),
            new BackupFinding("windows", BackupVerdict.Failed, "The backup leaves out *.tmp, which the exclusions do not list."),
        ]);
    }

    [Fact]
    public async Task A_proof_outside_every_backup_entry_fails()
    {
        // Arrange
        _scenario.Proofs = """{ "path": "notes/kept.txt" }, { "path": "letters/kept.txt" }""";
        _scenario.MachineRoot = @"C:\\Users\\other";

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            new BackupFinding("home", BackupVerdict.Failed, "The proof letters/kept.txt is in no backup entry of the platform linux."),
            new BackupFinding("desktop", BackupVerdict.Failed, "The proof notes/kept.txt is in no backup entry of the platform windows."),
        ]);
    }

    [Theory]
    [InlineData("/home/example/notes", "declared", """, "declaration": "config/editor.json" """, "linux/Other", "The entry Notes has the source backup for the same path or a directory above it.")]
    [InlineData("~/.cache/kept", "backup", "", "linux/Other", "The entry Cache has the source excluded for the same path or a directory above it.")]
    public async Task Entries_that_contradict_each_other_fail(string path, string source, string more, string name, string message)
    {
        // Arrange
        _scenario.AddLinux("Other", path, source, more);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding(name, BackupVerdict.Failed, message));
    }

    [Fact]
    public async Task An_excluded_or_declared_entry_can_be_below_a_backup_entry()
    {
        // Arrange
        _scenario.AddLinux("Image", "~/notes/system.iso", "excluded", """, "recovery": "download it" """);
        _scenario.AddLinux("Template", "~/notes/template.json", "declared", """, "declaration": "config/editor.json" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData("*.iso\n!kept.iso\n", "config/excludes.txt line 2: The pattern must not start with !")]
    [InlineData("\n[a-z]*\n", "config/excludes.txt line 2: The pattern must not have [")]
    public async Task An_unsupported_line_of_the_exclude_file_is_refused(string content, string message)
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, content);

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_unsupported_exclude_of_the_windows_task_is_refused()
    {
        // Arrange
        _scenario.WindowsExcludes = """ "*.tmp", "%TEMP%/files" """;

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("$.windowsTask.excludes[1] must not have a variable", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_exclude_file_is_refused()
    {
        // Arrange
        File.Delete(Path.Join(_scenario.Root, CatalogScenario.ExcludeFile));

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("config/excludes.txt does not exist.");
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
