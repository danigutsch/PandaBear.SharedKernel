using System.Runtime.Versioning;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a restored collections tree is accepted only when it is a usable calendar, with one deliberate corruption per assertion.</summary>
public sealed class RadicaleRestoreTests
{
    /// <summary>Gets a value indicating whether symbolic links and control characters in file names can be created.</summary>
    public static bool Unix => !OperatingSystem.IsWindows();

    [Fact]
    public async Task A_healthy_tree_is_proven_and_names_what_it_found()
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.Verify(RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldBe("OK 1 collection(s), 2 item(s), canary restore-canary present: shared/family\n");
        run.Error.ShouldBeEmpty();
    }

    [Fact]
    public async Task Several_collections_and_cards_are_counted_and_listed_in_order()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Collection("users/alice/contacts", "{\"tag\": \"VADDRESSBOOK\"}");
        tree.Item("users/alice/contacts", "alice.vcf", "BEGIN:VCARD\nVERSION:3.0\nUID:card-1\nFN:A\nEND:VCARD\n");
        tree.Item("shared/family", "UPPER.ICS", RadicaleTree.Event("upper-case-suffix"));

        var run = await tree.Verify(RadicaleTree.Canary, "shared/family", "users/alice/contacts");

        run.Output.ShouldBe("OK 2 collection(s), 4 item(s), canary restore-canary present: shared/family, users/alice/contacts\n");
    }

    [Fact]
    public async Task An_absent_directory_is_not_a_restore()
    {
        using var tree = new RadicaleTree();

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBeEmpty();
        run.Error.ShouldContain("FAIL the restore directory does not exist - the restore produced nothing (a --include or --tag that matches no snapshot path exits 0)", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_empty_directory_is_a_restore_that_did_not_happen()
    {
        using var tree = new RadicaleTree();
        Directory.CreateDirectory(tree.Root);

        var run = await tree.Verify(RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("FAIL not one directory holds a .Radicale.props - this is an empty restore, not a calendar", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL shared/family: missing from the restored tree (restored: nothing)", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL restore-canary: the canary event is not in the restored tree", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_missing_collection_is_named_beside_the_ones_that_came_back()
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.Verify(RadicaleTree.Canary, "shared/family", "shared/work");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL shared/work: missing from the restored tree (restored: ['shared/family'])\n");
    }

    [Fact]
    public async Task An_item_without_its_properties_file_does_not_make_a_collection()
    {
        using var tree = RadicaleTree.Healthy();
        File.Delete(Path.Join(tree.Root, "shared/family/.Radicale.props"));

        var run = await tree.Verify(RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("FAIL not one directory holds a .Radicale.props", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL shared/family: missing", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json", ".Radicale.props: unreadable (not valid JSON)")]
    [InlineData("[\"a\"]", ".Radicale.props: not a JSON object")]
    [InlineData("{\"tag\": \"VCALENDAR\", \"count\": 3}", ".Radicale.props: count is a number, and Radicale rejects any non-string prop value on read")]
    [InlineData("{\"a\": null, \"b\": [1], \"c\": {}, \"d\": true}", ".Radicale.props: d is a boolean")]
    [InlineData("{\"a\": null}", ".Radicale.props: a is null")]
    [InlineData("", ".Radicale.props: unreadable (not valid JSON)")]
    public async Task A_properties_file_that_the_server_would_reject_fails(string props, string failure)
    {
        using var tree = RadicaleTree.Healthy();
        tree.Write("shared/family/.Radicale.props", props);

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain($"FAIL shared/family/{failure}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_properties_file_that_is_not_utf8_or_is_too_large_fails()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Write("shared/family/.Radicale.props", [0xFF, 0xFE, 0x7B]);
        tree.Collection("big", "{\"x\": \"" + new string('a', 70_000) + "\"}");

        var run = await tree.Verify();

        run.Error.ShouldContain("shared/family/.Radicale.props: unreadable (not valid UTF-8)", StringComparison.Ordinal);
        run.Error.ShouldContain("big/.Radicale.props: larger than 64 KiB", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_properties_name_that_is_a_directory_fails()
    {
        using var tree = RadicaleTree.Healthy();
        Directory.CreateDirectory(Path.Join(tree.Root, "odd/.Radicale.props"));

        var run = await tree.Verify();

        run.Error.ShouldContain("FAIL odd/.Radicale.props: is not a regular file", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:x\r\nSUMMARY:stops mid-obj", "second.ics: does not end with END:VCALENDAR - truncated object")]
    [InlineData("BEGIN:VCARD\nUID:x\nEND:VCALENDAR\n", "second.ics: does not end with END:VCARD - truncated object")]
    [InlineData("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n", "second.ics: no UID - the item has no identity to sync under")]
    [InlineData("BEGIN:VCALENDAR\r\nUID:\r\nEND:VCALENDAR\r\n", "second.ics: no UID")]
    [InlineData("", "second.ics: empty")]
    [InlineData("\r\n \r\n\r\n", "second.ics: empty")]
    [InlineData("<html>not a calendar and a long first line of more than thirty characters</html>", "second.ics: starts '<html>not a calendar and a lon', not a calendar or card")]
    public async Task An_item_that_is_not_a_whole_object_with_an_identity_fails(string content, string failure)
    {
        using var tree = RadicaleTree.Healthy();
        tree.Item("shared/family", "second.ics", content);

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain($"FAIL shared/family/{failure}", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_item_that_is_not_utf8_or_is_too_large_fails()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Bytes("shared/family", "second.ics", [0xC3, 0x28]);
        tree.Bytes("shared/family", "huge.vcf", new byte[(8 * 1024 * 1024) + 1]);

        var run = await tree.Verify();

        run.Error.ShouldContain("shared/family/second.ics: unreadable (not valid UTF-8)", StringComparison.Ordinal);
        run.Error.ShouldContain("shared/family/huge.vcf: larger than 8192 KiB", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_item_that_fails_cannot_supply_the_canary()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Item("shared/family", "canary.ics", "BEGIN:VCALENDAR\r\nUID:" + RadicaleTree.Canary + "\r\n");

        var run = await tree.Verify();

        run.Error.ShouldContain("canary.ics: does not end with END:VCALENDAR", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL restore-canary: the canary event is not in the restored tree. Either the snapshot predates", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_tree_without_the_canary_is_not_proven_even_when_everything_else_is_whole()
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.Verify("planted-by-someone-else", "shared/family");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("FAIL planted-by-someone-else: the canary event is not in the restored tree.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\r\n")]
    [InlineData("\n")]
    [InlineData("\r")]
    public async Task A_long_uid_folded_over_lines_is_still_the_canary(string newline)
    {
        var uid = new string('a', 80);
        using var tree = RadicaleTree.Healthy();
        var folded = uid[..70] + newline + " " + uid[70..];
        tree.Item("shared/family", "canary.ics", RadicaleTree.Event(folded, newline));

        var run = await tree.Verify(uid);

        run.ExitCode.ShouldBe(0, run.Error);
    }

    [Fact]
    public async Task A_continuation_with_a_tab_joins_the_line_before_it()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Item("shared/family", "canary.ics", RadicaleTree.Event("part-one\r\n\tpart-two"));

        var run = await tree.Verify("part-onepart-two");

        run.ExitCode.ShouldBe(0, run.Error);
    }

    [Fact]
    public async Task The_servers_own_siblings_and_other_files_are_not_read_as_items()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Item("shared/family", ".Radicale.cache", "garbage");
        tree.Item("shared/family", ".hidden.ics", "garbage");
        tree.Item("shared/family", "notes.txt", "garbage");
        tree.Item("shared/family", "noextension", "garbage");

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldContain("2 item(s)", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Symbolic links need privileges on Windows.")]
    public async Task A_link_is_reported_and_never_followed()
    {
        using var tree = RadicaleTree.Healthy();
        var outside = tree.PathOf("outside");
        Directory.CreateDirectory(outside);
        RadicaleTree.Link(outside, ".Radicale.props", "{}");
        RadicaleTree.Link(outside, "elsewhere.ics", RadicaleTree.Event("elsewhere"));
        Directory.CreateSymbolicLink(Path.Join(tree.Root, "shared/linked"), outside);
        File.CreateSymbolicLink(Path.Join(tree.Root, "shared/family/via-link.ics"), Path.Join(outside, "elsewhere.ics"));

        var run = await tree.Verify(RadicaleTree.Canary, "shared/linked");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("FAIL shared/linked: is a symbolic link, which a restore is not followed through", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL shared/family/via-link.ics: is a symbolic link", StringComparison.Ordinal);
        run.Error.ShouldContain("FAIL shared/linked: missing from the restored tree (restored: ['shared/family'])", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Symbolic links need privileges on Windows.")]
    public async Task A_declared_relative_link_inside_the_root_is_accepted_and_never_followed()
    {
        using var tree = RadicaleTree.Healthy();
        Directory.CreateDirectory(Path.Join(tree.Root, "users/alice"));
        Directory.CreateSymbolicLink(Path.Join(tree.Root, "users/alice/family"), "../../shared/family");

        var run = await tree.VerifyWithLinks(["family"], RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldBe("OK 1 collection(s), 2 item(s), canary restore-canary present: shared/family\n");
        (await tree.Verify(RadicaleTree.Canary, "shared/family")).Error.ShouldBe("FAIL users/alice/family: is a symbolic link, which a restore is not followed through\n");
    }

    [Theory(SkipUnless = nameof(Unix), Skip = "Symbolic links need privileges on Windows.")]
    [InlineData("../../../escape", "family")]
    [InlineData("/etc", "family")]
    [InlineData("../../shared/family", "other")]
    public async Task A_link_is_still_refused_when_its_target_leaves_the_root_is_absolute_or_its_name_is_not_declared(string target, string name)
    {
        using var tree = RadicaleTree.Healthy();
        Directory.CreateDirectory(Path.Join(tree.Root, "users/alice"));
        Directory.CreateSymbolicLink(Path.Join(tree.Root, "users/alice/family"), target);

        var run = await tree.VerifyWithLinks([name], RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL users/alice/family: is a symbolic link, which a restore is not followed through\n");
    }

    [Theory]
    [InlineData("a/b")]
    [InlineData("..")]
    [InlineData("")]
    public async Task A_link_name_that_is_not_one_file_name_is_refused(string name)
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.VerifyWithLinks([name], RadicaleTree.Canary, "shared/family");

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("a link name is one file name", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Symbolic links need privileges on Windows.")]
    public async Task A_root_that_is_a_link_is_refused()
    {
        using var tree = RadicaleTree.Healthy();
        Directory.CreateSymbolicLink(tree.PathOf("alias"), tree.Root);

        var run = await tree.VerifyRoot(tree.PathOf("alias"), RadicaleTree.Canary);

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldBe("FAIL the restore directory is a symbolic link, which is not followed\n");
    }

    [Fact]
    public async Task A_collection_directly_in_the_root_is_named_with_a_dot()
    {
        using var tree = new RadicaleTree();
        tree.Collection(string.Empty, "{}");
        tree.Item(string.Empty, "canary.ics", RadicaleTree.Event(RadicaleTree.Canary));

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(0, run.Error);
        run.Output.ShouldBe("OK 1 collection(s), 1 item(s), canary restore-canary present: .\n");
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Directory permissions are a Unix concept.")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_root_that_cannot_be_listed_fails_instead_of_passing()
    {
        using var tree = RadicaleTree.Healthy();
        using var closed = new ClosedPath(tree.Root);

        var run = await tree.Verify();

        if (!closed.CanList)
        {
            run.ExitCode.ShouldBe(1);
            run.Error.ShouldContain("FAIL .: unreadable", StringComparison.Ordinal);
        }
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "File permissions are a Unix concept.")]
    [UnsupportedOSPlatform("windows")]
    public async Task An_item_that_cannot_be_opened_fails_instead_of_passing()
    {
        using var tree = RadicaleTree.Healthy();
        using var closed = new ClosedPath(Path.Join(tree.Root, "shared/family/second.ics"));

        var run = await tree.Verify();

        if (!closed.CanRead)
        {
            run.ExitCode.ShouldBe(1);
            run.Error.ShouldContain("FAIL shared/family/second.ics: unreadable\n", StringComparison.Ordinal);
        }
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Control characters are not allowed in Windows file names.")]
    public async Task A_file_name_cannot_reach_the_terminal_as_a_control_sequence()
    {
        using var tree = RadicaleTree.Healthy();
        tree.Item("shared/family", "evil\u001b[2J.ics", "garbage");

        var run = await tree.Verify();

        run.Error.ShouldContain("shared/family/evil?[2J.ics: starts 'garbage'", StringComparison.Ordinal);
        run.Error.ShouldNotContain("\u001b", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Deep paths are limited on Windows.")]
    public async Task A_tree_nested_deeper_than_any_calendar_is_reported_and_not_walked_further()
    {
        using var tree = RadicaleTree.Healthy();
        var deep = string.Join('/', Enumerable.Repeat("d", 70));
        Directory.CreateDirectory(Path.Join(tree.Root, deep));

        var run = await tree.Verify();

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("nested deeper than 64 directories", StringComparison.Ordinal);
    }

    [Fact(SkipUnless = nameof(Unix), Skip = "Directory permissions are a Unix concept.")]
    [UnsupportedOSPlatform("windows")]
    public async Task A_directory_that_cannot_be_listed_fails_instead_of_passing()
    {
        using var tree = RadicaleTree.Healthy();
        Directory.CreateDirectory(Path.Join(tree.Root, "closed"));
        using var closed = new ClosedPath(Path.Join(tree.Root, "closed"));

        var run = await tree.Verify();

        if (!closed.CanList)
        {
            run.ExitCode.ShouldBe(1);
            run.Error.ShouldContain("FAIL closed: unreadable", StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("../escape")]
    [InlineData("/rooted")]
    [InlineData("a//b")]
    [InlineData("a/./b")]
    [InlineData("a\\b")]
    [InlineData(" padded")]
    [InlineData("")]
    public async Task An_expected_collection_that_is_not_a_relative_path_is_refused(string expected)
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.Verify(RadicaleTree.Canary, expected);

        run.ExitCode.ShouldBe(1);
        run.Output.ShouldBeEmpty();
        run.Error.ShouldStartWith("The canary UID and each expected collection must be nonempty text", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("two\nlines")]
    public async Task A_canary_that_is_not_plain_text_is_refused(string canary)
    {
        using var tree = RadicaleTree.Healthy();

        var run = await tree.Verify(canary);

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldStartWith("The canary UID", StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_that_is_not_a_link_is_never_allowed()
    {
        using var tree = RadicaleTree.Healthy();
        var plain = new FileInfo(Path.Join(tree.Root, "shared/family/.Radicale.props"));
        var policy = new RadicaleLinkPolicy(new HashSet<string>([plain.Name], StringComparer.Ordinal), tree.Root);

        policy.Allows(plain).ShouldBeFalse();
    }
}
