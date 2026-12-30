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
    public async Task A_windows_task_and_its_entries_can_be_below_the_profile_folder()
    {
        // Arrange
        _scenario.UseWindowsHome();
        _scenario.AddWindows("Lost", @"~\\AppData\\Local\\Temp\\kept", "backup");
        _scenario.AddWindows("Credentials", "~/Restic.env", "backup");
        _scenario.AddWindows("Absolute", @"C:\\Users\\example\\pictures", "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            new BackupFinding("windows/Lost", BackupVerdict.Failed, "The exclude AppData/Local/Temp leaves it out of the backup."),
            new BackupFinding("windows/Lost", BackupVerdict.Failed, "The entry Temp has the source excluded for the same path or a directory above it."),
            new BackupFinding("windows/Credentials", BackupVerdict.Failed, "The backup always leaves out its credential file."),
            new BackupFinding("windows/Absolute", BackupVerdict.Failed, "No backup of the platform has a root that holds the path."),
        ]);
    }

    [Fact]
    public async Task A_windows_entry_below_the_profile_folder_needs_such_a_root()
    {
        // Arrange
        _scenario.AddWindows("Pictures", "~/pictures", "backup");

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldNotBeNull().ShouldContain("$.entries[5].path starts with ~, so", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_exclude_on_a_drive_is_refused_when_the_profile_folder_is_not_known()
    {
        // Arrange
        _scenario.UseWindowsHome();
        _scenario.WindowsExcludes = """ "C:/Users/example/notes" """;

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldNotBeNull().ShouldContain("$.windowsTask.excludes[0] must not start with a drive", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_root_and_a_credential_file_of_which_one_is_absolute_cannot_be_compared()
    {
        // Arrange
        _scenario.UseWindowsHome();
        _scenario.WindowsCredentialFile = @"C:\\Users\\example\\restic.env";

        // Act
        var refusal = await CatalogScenario.RefusalOf(_scenario.Check);

        // Assert
        refusal.ShouldNotBeNull().ShouldContain("$.windowsTask.root and credentialFile cannot be compared", StringComparison.Ordinal);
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
    [InlineData("pending")]
    [InlineData("lock")]
    public async Task A_file_that_exists_while_the_credentials_are_written_is_not_in_the_backup(string purpose)
    {
        // Arrange
        _scenario.MoreOfWindows = """, "vault": { "distribution": "Example", "program": "/opt/vault", "accountPasswordItem": "a", "repositoryPasswordItem": "b" }""";
        _scenario.Entries.Add($$"""{ "name": "Rest", "platform": "windows", "path": "C:\\Users\\example\\.restic.env.backups-{{purpose}}", "source": "backup" }""");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("windows/Rest", BackupVerdict.Failed, "The backup always leaves out its credential file.")]);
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

    [Fact]
    public async Task The_private_key_of_a_proof_must_be_in_a_backup_entry_too()
    {
        // Arrange
        _scenario.Proofs = $$"""{ "path": "notes/cert.pem", "syncthingDevice": "{{TestCertificate.Create().Device}}", "syncthingKey": "sync/key.pem" }""";

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("home", BackupVerdict.Failed, "The proof sync/key.pem is in no backup entry of the platform linux.")]);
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
    [InlineData("/home/example", "/home/example/.cache", "~/.cache/x")]
    [InlineData("~", "/home/example/.cache", "~/.cache/x")]
    [InlineData("/home/example", "$HOME/.cache", "/home/example/.cache/x")]
    public async Task The_spelling_of_the_declared_home_makes_no_difference(string root, string exclude, string path)
    {
        // Arrange
        _scenario.SourceRoot = root;
        _scenario.Write(CatalogScenario.ExcludeFile, exclude + "\n");
        _scenario.AddLinux("Lost", path, "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("linux/Lost", BackupVerdict.Failed, $"The exclude {exclude} leaves it out of the backup."));
    }

    [Theory]
    [InlineData("~", "*.iso", "/home/example/notes", "sharedkernel-backups.json: $.sources[0].home is required, because root starts with ~.")]
    [InlineData("/home/example", "\n$HOME/.cache", "/home/example/notes", "config/excludes.txt line 2: The pattern starts with $HOME, so .config/sharedkernel-backups.json needs $.sources[0].home.")]
    [InlineData("/home/example", "*.iso", "~/notes", "sharedkernel-backup-catalog.json: $.entries[0].path starts with ~, so .config/sharedkernel-backups.json needs the same home in every source.")]
    public async Task A_home_that_is_needed_but_not_declared_is_refused(string root, string excludes, string path, string message)
    {
        // Arrange
        _scenario.HomeMember = string.Empty;
        _scenario.SourceRoot = root;
        _scenario.Write(CatalogScenario.ExcludeFile, excludes);
        _scenario.Entries.Clear();
        _scenario.AddLinux("Notes", path, "backup");

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldEndWith(message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Absolute_paths_need_no_home()
    {
        // Arrange
        _scenario.HomeMember = string.Empty;
        _scenario.SourceRoot = CatalogScenario.Home;
        _scenario.Write(CatalogScenario.ExcludeFile, "*.iso\n");
        _scenario.Exclusions.Remove(("linux", "$HOME/.cache"));
        _scenario.Entries.RemoveRange(0, 3);
        _scenario.AddLinux("Notes", "/home/example/notes", "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Fact]
    public async Task An_entry_below_the_home_is_ambiguous_with_two_homes()
    {
        // Arrange
        _scenario.AddSource("other", "~", "/home/other", "*.iso\n");

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("$.entries[0].path starts with ~, but the sources have different homes. Use an absolute path.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_entry_below_the_home_needs_the_home_of_every_source()
    {
        // Arrange
        _scenario.MoreSources = """, { "name": "other", "environmentFile": "~/other.env", "root": "/srv" }""";

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldEndWith("$.entries[0].path starts with ~, so .config/sharedkernel-backups.json needs the same home in every source.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("caf\u00e9")]
    [InlineData("cafe\u0301")]
    public async Task An_excluded_entry_is_not_proven_by_a_pattern_for_one_form_of_its_characters(string name)
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, $"$HOME/.cache\n*.iso\n$HOME/{name}\n");
        _scenario.Exclusions.Add(("linux", $"$HOME/{name}"));
        _scenario.AddLinux("Old", $"~/{name}", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Old", BackupVerdict.Failed, "The excludes of the backup do not match the path in every Unicode form. Exclude the composed and the decomposed form of each name.")]);
    }

    [Fact]
    public async Task An_excluded_entry_is_not_proven_when_its_names_can_have_different_forms()
    {
        // Arrange
        string[] patterns = ["$HOME/caf\u00e9/na\u00efve", "$HOME/cafe\u0301/nai\u0308ve"];
        _scenario.Write(CatalogScenario.ExcludeFile, $"$HOME/.cache\n*.iso\n{string.Join('\n', patterns)}\n");
        _scenario.Exclusions.AddRange(patterns.Select(static pattern => ("linux", pattern)));
        _scenario.AddLinux("Old", "~/caf\u00e9/na\u00efve", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Old", BackupVerdict.Failed, "The excludes of the backup do not match the path in every Unicode form. Exclude the composed and the decomposed form of each name.")]);
    }

    [Fact]
    public async Task An_excluded_entry_above_the_root_of_a_backup_must_be_left_out_by_that_backup()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "$HOME/.cache\n*.iso\n/srv/data\n");
        _scenario.Exclusions.Add(("linux", "/srv/data"));
        _scenario.AddSource("part", "/srv/data/part", CatalogScenario.Home, "*.iso\n");
        _scenario.AddLinux("Data", "/srv/data", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().ShouldBe(new BackupFinding("linux/Data", BackupVerdict.Failed, "No exclude of the backup matches the path."));
    }

    [Fact]
    public async Task An_excluded_entry_is_proven_by_wildcards_for_every_form_of_each_name()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "$HOME/.cache\n*.iso\n$HOME/caf*/na*\n");
        _scenario.Exclusions.Add(("linux", "$HOME/caf*/na*"));
        _scenario.AddLinux("Old", "~/caf\u00e9/na\u00efve", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Fact]
    public async Task An_excluded_entry_can_have_sixty_four_forms()
    {
        // Arrange
        _scenario.AddLinux("Deep", "~/.cache" + string.Concat(Enumerable.Repeat("/\u00e9", 6)), "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(100)]
    public async Task An_excluded_entry_with_more_forms_is_refused(int names)
    {
        // Arrange
        _scenario.AddLinux("Deep", "~/.cache" + string.Concat(Enumerable.Repeat("/\u00e9", names)), "excluded", """, "recovery": "download it" """);

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe(".config/sharedkernel-backup-catalog.json: $.entries[5].path has more than 64 Unicode forms, because too many of its names have characters with two forms. Use a directory above it.");
    }

    [Theory]
    [InlineData("$HOME/caf\u00e9\n$HOME/cafe\u0301")]
    [InlineData("$HOME/caf*")]
    public async Task An_excluded_entry_is_proven_when_every_form_of_its_characters_is_left_out(string excludes)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(excludes);
        _scenario.Write(CatalogScenario.ExcludeFile, $"$HOME/.cache\n*.iso\n{excludes}\n");
        _scenario.Exclusions.AddRange(excludes.Split('\n').Select(static pattern => ("linux", pattern)));
        _scenario.AddLinux("Old", "~/caf\u00e9", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData("*.iso", "~/caf\u00e9")]
    [InlineData("caf\u00e9", "~/letters")]
    public async Task Accented_text_is_refused_without_unicode_data(string exclude, string path)
    {
        // Arrange
        _scenario.HasUnicodeData = false;
        _scenario.Write(CatalogScenario.ExcludeFile, exclude);
        _scenario.AddLinux("Letters", path, "backup");

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("DOTNET_SYSTEM_GLOBALIZATION_INVARIANT", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("root")]
    [InlineData("home")]
    [InlineData("windowsTask.excludes")]
    public async Task An_accented_declaration_is_refused_without_unicode_data(string member)
    {
        // Arrange
        _scenario.HasUnicodeData = false;
        switch (member)
        {
            case "root":
                _scenario.SourceRoot = "/srv/caf\u00e9";
                break;
            case "home":
                _scenario.HomeMember = ", \"home\": \"/home/caf\u00e9\"";
                break;
            default:
                _scenario.WindowsExcludes = "\"caf\u00e9\"";
                break;
        }

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldContain("caf\u00e9 has characters that are not ASCII", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Unaccented_text_is_checked_without_unicode_data()
    {
        // Arrange
        _scenario.HasUnicodeData = false;

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Fact]
    public async Task Each_source_resolves_its_own_home()
    {
        // Arrange
        _scenario.AddSource("other", "~", "/home/other", "$HOME/.cache\n");
        _scenario.Entries.RemoveRange(0, 3);
        _scenario.AddLinux("Notes", "/home/example/notes", "backup");
        _scenario.AddLinux("Lost", "/home/other/.cache/x", "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding("linux/Lost", BackupVerdict.Failed, "The exclude $HOME/.cache leaves it out of the backup.")]);
    }

    [Fact]
    public async Task One_of_two_sources_is_enough_for_a_backup_entry_but_not_for_an_excluded_one()
    {
        // Arrange
        _scenario.AddSource("second", "/home/example", CatalogScenario.Home, "*.iso\n");
        _scenario.AddLinux("Held", "~/.cache/kept", "backup");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldNotContain(new BackupFinding("linux/Held", BackupVerdict.Failed, "The exclude $HOME/.cache leaves it out of the backup."));
        findings.ShouldContain(new BackupFinding("linux/Cache", BackupVerdict.Failed, "No exclude of the backup matches the path."));
    }

    [Theory]
    [InlineData("$HOME/**")]
    [InlineData("/home")]
    [InlineData("example")]
    [InlineData("*")]
    public async Task An_exclude_of_the_root_or_above_it_hides_every_entry(string exclude)
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, exclude + "\n");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("linux/Notes", BackupVerdict.Failed, $"The exclude {exclude} leaves it out of the backup."));
    }

    [Fact]
    public async Task An_exclude_of_the_content_of_a_directory_does_not_prove_an_excluded_entry()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "$HOME/.cache/*\n*.iso\n");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("linux/Cache", BackupVerdict.Failed, "No exclude of the backup matches the path."));
    }

    [Fact]
    public async Task Another_form_of_the_same_characters_hides_an_entry_but_does_not_prove_an_excluded_one()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "$HOME/.cache\n*.iso\n$HOME/cafe\u0301\n");
        _scenario.AddLinux("Lost", "~/caf\u00e9/menu", "backup");
        _scenario.AddLinux("Kept", "~/caf\u00e9/old", "excluded", """, "recovery": "download it" """);

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldContain(new BackupFinding("linux/Lost", BackupVerdict.Failed, "The exclude $HOME/cafe\u0301 leaves it out of the backup."));
        findings.ShouldContain(new BackupFinding("linux/Kept", BackupVerdict.Failed, "No exclude of the backup matches the path."));
    }

    [Fact]
    public async Task An_exclude_file_can_have_a_byte_order_mark_windows_line_endings_and_indented_lines()
    {
        // Arrange
        _scenario.Write(CatalogScenario.ExcludeFile, "\uFEFF$HOME/.cache\r\n  # large files\r\n\t*.iso\u00a0\r\n\r\n");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [SymbolicLinkFact]
    public async Task An_exclude_file_behind_a_link_is_refused_with_its_name()
    {
        // Arrange
        File.Move(Path.Join(_scenario.Root, CatalogScenario.ExcludeFile), Path.Join(_scenario.Root, "config/real.txt"));
        File.CreateSymbolicLink(Path.Join(_scenario.Root, CatalogScenario.ExcludeFile), "real.txt");

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldStartWith("config/excludes.txt: ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_directory_in_place_of_the_exclude_file_is_refused_with_its_name()
    {
        // Arrange
        File.Delete(Path.Join(_scenario.Root, CatalogScenario.ExcludeFile));
        Directory.CreateDirectory(Path.Join(_scenario.Root, CatalogScenario.ExcludeFile));

        // Act
        var check = async () => await _scenario.Check();

        // Assert
        var exception = await check.ShouldThrow<InvalidOperationException>();
        exception.Message.ShouldBe("config/excludes.txt cannot be read.");
    }

    [Theory]
    [InlineData("  !kept.iso\n", "config/excludes.txt line 1: The pattern must not start with !")]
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

    [Theory]
    [InlineData("~/notes/a", "backup", "", null)]
    [InlineData("~/.cache/a", "backup", "", "The exclude $HOME/.cache leaves it out of the backup.")]
    [InlineData("/srv/a", "backup", "", "No backup of the platform has a root that holds the path.")]
    [InlineData("~/.cache/a", "excluded", """, "recovery": "sign in" """, null)]
    [InlineData("~/a", "excluded", """, "recovery": "sign in" """, "No exclude of the backup matches the path.")]
    public async Task An_entry_of_wsl_is_compared_with_the_linux_sources(string path, string source, string more, string? message)
    {
        // Arrange
        _scenario.Entries.Add($$"""{ "name": "App", "platform": "wsl", "path": "{{path}}", "source": "{{source}}"{{more}} }""");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            message is null
                ? new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups.")
                : new BackupFinding("wsl/App", BackupVerdict.Failed, message),
        ]);
    }

    [Theory]
    [InlineData("cargo", "", "", false)]
    [InlineData("npm", "", "", false)]
    [InlineData("pinned", "", "", true)]
    [InlineData("snap", "", "", true)]
    [InlineData("apt", "", "", true)]
    [InlineData("cargo", """, "absentOn": { "macos": "The tool has no build for it." } """, "", true)]
    [InlineData("cargo", """, "absentOn": { "windows": "The tool has no build for it." } """, "", false)]
    [InlineData("cargo", "", """{ "name": "Tool", "platform": "macos", "path": "~/a", "source": "excluded", "recovery": "a" }""", true)]
    [InlineData("cargo", "", """{ "name": "Tool", "platform": "wsl", "path": "~/a", "source": "backup" }""", false)]
    public async Task A_name_needs_an_entry_or_a_reason_for_each_platform_of_its_package_managers(string manager, string more, string other, bool passes)
    {
        // Arrange
        ArgumentNullException.ThrowIfNull(other);
        _scenario.AddLinux("Tool", "~/tool", "backup", $$""", "packages": { "{{manager}}": ["tool"] }{{more}}""");
        if (other.Length > 0)
        {
            _scenario.Entries.Add(other);
        }

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe(
        [
            passes
                ? new BackupFinding("catalog", BackupVerdict.Passed, "The catalog agrees with the declared backups.")
                : new BackupFinding("linux/Tool", BackupVerdict.Failed, "A package manager of the entry also reaches macos. The name needs an entry for it, or a reason in absentOn."),
        ]);
    }

    [Fact]
    public async Task A_name_that_is_only_reinstalled_on_the_other_platform_needs_no_entry_there()
    {
        // Arrange
        _scenario.Entries.Add("""{ "name": "Tool", "platform": "macos", "path": "~/tool", "source": "excluded", "recovery": "a", "packages": { "cargo": ["tool"] } }""");
        _scenario.Reinstalls.Add("""{ "name": "Tool", "packages": { "cargo": ["tool"] }, "platforms": ["linux"] }""");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldHaveSingleItem().Verdict.ShouldBe(BackupVerdict.Passed);
    }

    [Theory]
    [InlineData("macos", "~/Library/app")]
    [InlineData("macos", "/Applications/app")]
    [InlineData("android", "In the settings of the app: caf\u00e9")]
    public async Task An_excluded_entry_without_a_backup_of_its_platform_needs_only_its_recovery(string platform, string path)
    {
        // Arrange
        _scenario.HomeMember = string.Empty;
        _scenario.HasUnicodeData = false;
        _scenario.SourceRoot = CatalogScenario.Home;
        _scenario.Write(CatalogScenario.ExcludeFile, "*.iso\n");
        _scenario.Exclusions.Remove(("linux", "$HOME/.cache"));
        _scenario.Entries.RemoveRange(0, 3);
        _scenario.AddLinux("Notes", "/home/example/notes", "backup");
        _scenario.Entries.Add($$"""{ "name": "Kept", "platform": "{{platform}}", "path": "{{path}}", "source": "excluded", "recovery": "sign in" }""");
        _scenario.Entries.Add($$"""{ "name": "Lost", "platform": "{{platform}}", "path": "{{path}}", "source": "excluded" }""");

        // Act
        var findings = await _scenario.Check();

        // Assert
        findings.ShouldBe([new BackupFinding($"{platform}/Lost", BackupVerdict.Failed, "An excluded entry needs recovery.")]);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
