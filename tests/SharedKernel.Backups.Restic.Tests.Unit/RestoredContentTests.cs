using System.Runtime.Versioning;
using System.Text;

namespace SharedKernel.Backups.Restic.Tests.Unit;

/// <summary>Tests the proof of the content of a restored file: YAML, a member with a value, and an address of a declared origin.</summary>
[Trait(TestTraitNames.CapabilityName, "RestoreProof")]
[SupportedOSPlatform("linux")]
public sealed class RestoredContentTests : IDisposable
{
    private const string NotYaml = "The restored file is not valid YAML of the supported subset.";
    private const string NoMember = "The restored file has no value at the declared member.";
    private const string NoOrigin = "The restored file has no address of the declared origin at the declared member.";

    private readonly BackupScenario _scenario = new();

    [LinuxTheory]
    [InlineData("a: 1\n")]
    [InlineData("\uFEFF---\na:\n  - b: c\n...\n")]
    [InlineData("a: &anchor 1\n")]
    public async Task A_yaml_document_with_a_mapping_passes(string content)
    {
        // Act
        var finding = await _scenario.ProveContent(content, """ "content": "yaml" """);

        // Assert
        finding.ShouldBe(new BackupFinding("notes/kept.txt", BackupVerdict.Passed, "The restored file is valid yaml."));
    }

    [LinuxTheory]
    [InlineData("a: 1\n---\nb: 2\n", NotYaml)]
    [InlineData("a: 1\n...\n---\nb: 2\n", NotYaml)]
    [InlineData("a: [1\n", NotYaml)]
    [InlineData("# only a note\n", NotYaml)]
    [InlineData("a: 1\nb: 2\na: 3\n", NotYaml)]
    [InlineData("a:\n  - { b: 1, b: 2 }\n", NotYaml)]
    [InlineData("- a\n", "The restored file is not a YAML mapping.")]
    [InlineData("text\n", "The restored file is not a YAML mapping.")]
    [InlineData("a: &b 1\nc: *b\n", "The restored file has a YAML alias, which is not supported.")]
    [InlineData("a: &b 1\nc: [{ d: *b }]\n", "The restored file has a YAML alias, which is not supported.")]
    public async Task A_yaml_file_that_is_no_single_mapping_without_aliases_fails(string content, string message)
    {
        // Act
        var finding = await _scenario.ProveContent(content, """ "content": "yaml" """);

        // Assert
        finding.ShouldBe(new BackupFinding("notes/kept.txt", BackupVerdict.Failed, message));
    }

    [LinuxFact]
    public async Task A_yaml_file_that_is_not_utf8_fails()
    {
        // Arrange
        _scenario.OnRestore = static destination => File.WriteAllBytes(Path.Join(destination, "notes/kept.txt"), [.. "a: "u8, 0xFF]);

        // Act
        var finding = await _scenario.ProveContent("a: 1", """ "content": "yaml" """);

        // Assert
        finding.Message.ShouldBe(NotYaml);
    }

    [LinuxFact]
    public async Task A_yaml_file_over_the_limit_of_the_reader_is_told_apart()
    {
        // Act
        var finding = await _scenario.ProveContent("a: 1\n#" + new string('x', 1024 * 1024), """ "content": "yaml" """);

        // Assert
        finding.ShouldBe(new BackupFinding("notes/kept.txt", BackupVerdict.Failed, "The restored file is larger than 1 MiB, the limit for YAML, so its content is not checked."));
    }

    [LinuxTheory]
    [InlineData("json", "{ \"a\": null }", "*", false)]
    [InlineData("json", "{ \"a\": 0 }", "*", true)]
    [InlineData("json", "{}", "*", false)]
    [InlineData("json", "[]", "*", false)]
    [InlineData("json", "[false]", "*", true)]
    [InlineData("json", "7", "*", false)]
    [InlineData("json", "{ \"a\": \" \" }", "a", false)]
    [InlineData("json", "{ \"a\": {} }", "a", false)]
    [InlineData("json", "{ \"a\": [] }", "a", false)]
    [InlineData("json", "{ \"a\": [null] }", "a", true)]
    [InlineData("json", "{ \"a\": [{}, { \"b\": \"c\" }] }", "a/*/b", true)]
    [InlineData("json", "{ \"a\": [{}, { \"b\": \"c\" }] }", "a/b", false)]
    [InlineData("json", "{ \"A\": 1 }", "a", false)]
    [InlineData("json", "{ \"@type\": \"c\" }", "@type", true)]
    [InlineData("jsonc", "// note\n{ \"a\": 1, }", "a", true)]
    [InlineData("yaml", "a:\n  - b: c\n", "a/*/b", true)]
    [InlineData("yaml", "a: ''\n", "a", false)]
    [InlineData("yaml", "a:\n", "a", false)]
    [InlineData("yaml", "a: ~\n", "a", false)]
    [InlineData("yaml", "a: null\n", "a", false)]
    [InlineData("yaml", "a: 'null'\n", "a", true)]
    [InlineData("yaml", "a: {}\n", "a", false)]
    [InlineData("yaml", "a: [1]\n", "a", true)]
    [InlineData("xml", "<a><b id=\"c\"/></a>", "a/b/@id", true)]
    [InlineData("xml", "<a><b id=\"\"/></a>", "a/b/@id", false)]
    [InlineData("xml", "<a><b id=\"c\"/></a>", "a/b/@name", false)]
    [InlineData("xml", "<a><b id=\"c\"/></a>", "b/@id", false)]
    [InlineData("xml", "<a><b id=\"c\"/></a>", "*/*/@id", true)]
    [InlineData("xml", "<a><b> </b><b>c</b></a>", "a/b", true)]
    [InlineData("xml", "<a><b> </b></a>", "a/b", false)]
    [InlineData("xml", "<a xmlns=\"urn:x\"><b>c</b></a>", "a/b", true)]
    public async Task A_member_needs_at_least_one_value(string format, string content, string member, bool hasValue)
    {
        // Act
        var finding = await _scenario.ProveContent(content, $$""" "content": "{{format}}", "member": "{{member}}" """);

        // Assert
        finding.ShouldBe(hasValue
            ? new BackupFinding("notes/kept.txt", BackupVerdict.Passed, $"The restored file is valid {format} and has a value at the declared member.")
            : new BackupFinding("notes/kept.txt", BackupVerdict.Failed, NoMember));
    }

    [LinuxFact]
    public async Task An_invalid_file_with_a_member_is_reported_as_invalid()
    {
        // Act
        var finding = await _scenario.ProveContent("{ \"a\": 1", """ "content": "json", "member": "a" """);

        // Assert
        finding.Message.ShouldBe("The restored file is not valid json.");
    }

    [LinuxFact]
    public async Task A_text_that_is_no_unicode_does_not_pass_as_a_value()
    {
        // Act
        var finding = await _scenario.ProveContent("""{ "a": "\ud800" }""", """ "content": "json", "member": "a" """);

        // Assert
        finding.Verdict.ShouldBe(BackupVerdict.Failed);
    }

    [LinuxTheory]
    [InlineData("https://git.example.invalid", true)]
    [InlineData("https://git.example.invalid/", true)]
    [InlineData("https://GIT.example.invalid:443", true)]
    [InlineData("https://git.example.invalid:8443", false)]
    [InlineData("https://git.example.invalid.evil.invalid", false)]
    [InlineData("https://user@git.example.invalid", false)]
    [InlineData("https://git.example.invalid/path", false)]
    [InlineData("https://git.example.invalid?query", false)]
    [InlineData("https://git.example.invalid/#fragment", false)]
    [InlineData("https://git.example.invalid/.", false)]
    [InlineData("https://git.example.invalid//", false)]
    [InlineData(" https://git.example.invalid", false)]
    [InlineData("http://git.example.invalid", false)]
    [InlineData("git.example.invalid", false)]
    public async Task One_value_of_the_member_must_be_an_address_of_the_declared_origin(string address, bool matches)
    {
        // Act
        var finding = await _scenario.ProveContent(
            $"logins:\n  - url: https://other.example.invalid\n  - url: '{address}'\n",
            """ "content": "yaml", "member": "logins/*/url", "memberOrigin": "https://git.example.invalid" """);

        // Assert
        finding.ShouldBe(matches
            ? new BackupFinding("notes/kept.txt", BackupVerdict.Passed, "The restored file is valid yaml and has an address of the declared origin at the declared member.")
            : new BackupFinding("notes/kept.txt", BackupVerdict.Failed, NoOrigin));
    }

    [LinuxTheory]
    [InlineData("json", "{ \"a\": \"https://git.example.invalid\" }", "a", true)]
    [InlineData("json", "{ \"a\": [\"https://git.example.invalid\"] }", "a", false)]
    [InlineData("json", "{ \"a\": 1 }", "a", false)]
    [InlineData("xml", "<a b=\"https://git.example.invalid\"/>", "a/@b", true)]
    [InlineData("xml", "<a>https://git.example.invalid</a>", "a", true)]
    [InlineData("xml", "<a><b>https://git.example.invalid</b></a>", "a", false)]
    public async Task Only_a_text_can_be_an_address(string format, string content, string member, bool matches)
    {
        // Act
        var finding = await _scenario.ProveContent(content, $$""" "content": "{{format}}", "member": "{{member}}", "memberOrigin": "https://git.example.invalid" """);

        // Assert
        finding.Verdict.ShouldBe(matches ? BackupVerdict.Passed : BackupVerdict.Failed);
    }

    [LinuxTheory]
    [InlineData("xml", "<a><b id=\"other\"/><b id=\"AB-1\"/></a>", "a/b/@id", true)]
    [InlineData("xml", "<a><b id=\"ab-1\"/></a>", "a/b/@id", false)]
    [InlineData("xml", "<a><b id=\"AB-1 \"/></a>", "a/b/@id", false)]
    [InlineData("xml", "<a><b id=\"AB-12\"/></a>", "a/b/@id", false)]
    [InlineData("json", "{ \"a\": [\"AB-1\"] }", "a/*", true)]
    [InlineData("json", "{ \"a\": [\"AB-1\"] }", "a", false)]
    [InlineData("yaml", "a: AB-1\n", "a", true)]
    [InlineData("yaml", "b: AB-1\n", "a", false)]
    public async Task One_text_at_the_member_must_be_the_declared_one(string format, string content, string member, bool matches)
    {
        // Act
        var finding = await _scenario.ProveContent(content, $$""" "content": "{{format}}", "member": "{{member}}", "memberEquals": "AB-1" """);

        // Assert
        finding.ShouldBe(matches
            ? new BackupFinding("notes/kept.txt", BackupVerdict.Passed, $"The restored file is valid {format} and has the declared text at the declared member.")
            : new BackupFinding("notes/kept.txt", BackupVerdict.Failed, "The restored file does not have the declared text at the declared member."));
    }

    [LinuxFact]
    public async Task A_member_of_many_wildcards_is_found_in_a_large_file()
    {
        // Arrange
        StringBuilder content = new("[");
        content.AppendJoin(',', Enumerable.Repeat("[[[[[[[null]]]]]]]", 100_000)).Append(']');

        // Act
        var finding = await _scenario.ProveContent(content.ToString(), """ "content": "json", "member": "*/*/*/*/*/*/*/*" """);

        // Assert
        finding.Message.ShouldBe(NoMember);
    }

    /// <inheritdoc />
    public void Dispose() => _scenario.Dispose();
}
