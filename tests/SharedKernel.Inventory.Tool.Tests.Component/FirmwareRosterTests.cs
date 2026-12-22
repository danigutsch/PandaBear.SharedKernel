using static SharedKernel.Inventory.Tool.Tests.Component.FirmwareSite;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a roster is validated completely before it is reported: every device answers how it is updated, what reads it, and when and by whom a version was established.</summary>
public sealed class FirmwareRosterTests
{
    private const string Good = "device: a, what: w, updatePath: human, reader: dmidecode";

    [Theory]
    [InlineData("{device: a, what: w, updatePath: human, reader: dmidecode}", "devices[2]: a: a device with no running version needs neverReadBecause")]
    [InlineData("{device: a, what: w, updatePath: manual, reader: x, neverReadBecause: r}", "devices[2]: a: updatePath is one of automatic, lane, human")]
    [InlineData("{device: a, what: w, updatePath: human, reader: none, neverReadBecause: r}", "reader none needs noReaderBecause")]
    [InlineData("{" + Good + ", running: {version: \"1\", readOn: \"2026-08-31\", readBy: robot}}", "readBy is lane or human")]
    [InlineData("{" + Good + ", running: {version: \"1\", readBy: lane}}", "devices[2]")]
    [InlineData("{" + Good + ", running: {version: \"1\", readOn: \"31-08-2026\", readBy: lane}}", "a date is written yyyy-MM-dd")]
    [InlineData("{" + Good + ", running: {version: \"1\", readOn: \"2026-08-31\", readBy: lane, releaseDate: soon}}", "a date is written yyyy-MM-dd")]
    [InlineData("{" + Good + ", neverReadBecause: r, latestKnown: {version: \"1\", checkedOn: later}}", "a date is written yyyy-MM-dd")]
    [InlineData("{" + Good + ", neverReadBecause: r, latestKnown: {checkedOn: \"2026-08-31\"}}", "devices[2]")]
    [InlineData("{" + Good + ", neverReadBecause: r, colour: red}", "devices[2]")]
    [InlineData("{" + Good + ", neverReadBecause: '   '}", "A reason is a nonempty text")]
    [InlineData("{" + Good + ", neverReadBecause: r, notes: ''}", "devices[2]")]
    [InlineData("[a, b]", "devices[2]")]
    public async Task A_device_that_leaves_a_question_unanswered_is_refused_naming_its_position(string device, string reason)
    {
        // Act
        var run = await Run(Roster(Device("ok", Reading("1")), device), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutAReport();
        run.Error.ShouldStartWith("Invalid firmware roster: ", StringComparison.Ordinal);
        run.Error.ShouldContain($"{reason}", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("version: 2\nstaleAfterDays: 90\ndevices: []\n")]
    [InlineData("version: 1\n")]
    [InlineData("version: 1\ndevices: []\n")]
    [InlineData("version: 1\nstaleAfterDays: 90\ndevices: []\nextra: 1\n")]
    [InlineData("version: 1\nstaleAfterDays: 90\ndevices: {a: b}\n")]
    [InlineData("version: 1\nstaleAfterDays: soon\ndevices: []\n")]
    [InlineData("version: 1\nstaleAfterDays: -1\ndevices: []\n")]
    [InlineData("not: [a mapping")]
    public async Task A_roster_with_a_bad_root_is_refused(string document)
    {
        // Act
        var run = await Run(document, "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutAReport();
        run.Error.ShouldStartWith("Invalid firmware roster", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[a]")]
    [InlineData("&a x")]
    [InlineData("!!str x")]
    [InlineData("\"a\\u0001b\"")]
    public async Task A_reason_that_is_not_plain_prose_is_refused(string reason)
    {
        // Act
        var run = await Run(Roster("{" + Good + ", neverReadBecause: " + reason + "}"), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldBeRefusedWithoutAReport();
        run.Error.ShouldContain("A reason is a nonempty text", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reason_or_a_name_over_its_limit_is_refused()
    {
        // Arrange
        var reason = await Run(Roster("{" + Good + ", neverReadBecause: " + new string('x', 4097) + "}"), "--today", Today);
        reason.ShouldNotLeakSecrets();

        // Act
        var name = await Run(Roster("{device: " + new string('d', 257) + ", what: w, updatePath: human, reader: x, neverReadBecause: r}"), "--today", Today);

        // Assert
        name.ShouldNotLeakSecrets();
        reason.Error.ShouldContain("A reason is a nonempty text", StringComparison.Ordinal);
        name.Error.ShouldContain("at most 256 characters", StringComparison.Ordinal);
        name.Output.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_file_is_refused_without_naming_its_path()
    {
        // Arrange
        using var directory = new TemporaryDirectory();

        // Act
        var run = await InventoryCommandHarness.Invoke("firmware", "status", "--site", Path.Join(directory.Path, "absent.yml"), "--today", Today);

        // Assert
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldBe("Invalid firmware roster.\n");
    }

    [Fact]
    public async Task The_fields_a_real_roster_carries_besides_the_ones_the_report_reads_are_accepted()
    {
        // Arrange
        var device = "{device: a, what: w, updatePath: lane, reader: x, notes: \"folded\\n prose\", running: {version: \"1\", readOn: \"2026-08-31\", readBy: human, releaseDate: \"2025-06-16\"}, latestKnown: {version: \"1\", checkedOn: \"2026-08-31\"}}";

        // Act
        var run = await Run(Roster(device), "--today", Today);

        // Assert
        run.ShouldNotLeakSecrets();
        run.ShouldSucceed();
        run.Output.ShouldStartWith("ok       a: w - 1 [lane] read 2026-08-31 by human\n", StringComparison.Ordinal);
    }
}
