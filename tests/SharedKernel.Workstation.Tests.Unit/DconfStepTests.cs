using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which dconf keys <see cref="DconfStep"/> writes, and which values it accepts.</summary>
[Trait(TestTraitNames.CapabilityName, "Dconf")]
[SupportedOSPlatform("linux")]
public sealed class DconfStepTests
{
    [LinuxFact]
    public async Task Only_the_keys_that_differ_are_written()
    {
        // Arrange
        using FakeDconf dconf = new();
        dconf.Values["/org/example/size"] = "5";
        dconf.Values["/org/example/theme"] = "'light'";
        var step = dconf.Step(("/org/example/theme", "'dark'"), ("/org/example/size", "5"), ("/org/example/fresh", "true"));

        // Act
        var plan = await StepRun.Plan(step);
        var planned = dconf.Writes;
        var report = await StepRun.Apply(step);

        // Assert
        plan.Descriptions().ShouldBe(
            ["set the dconf key /org/example/fresh to true (now unset)", "set the dconf key /org/example/theme to 'dark' (now 'light')"]);
        plan.PlannedChanges.All(static change => change.Privilege == ChangePrivilege.Unprivileged).ShouldBeTrue();
        planned.ShouldBeEmpty();
        report.IsComplete.ShouldBeTrue(report.Failure());
        dconf.Writes.Length.ShouldBe(2);
        dconf.Values["/org/example/theme"].ShouldBe("'dark'");
        await StepRun.ShouldBeSatisfied(step);
    }

    [LinuxFact]
    public async Task A_value_with_characters_of_a_shell_stays_one_argument()
    {
        // Arrange
        using FakeDconf dconf = new();
        const string Value = "'$(example) `example`; example \"a\" | example'";

        // Act
        var report = await StepRun.Apply(dconf.Step(("/org/example/key", Value)));

        // Assert
        report.IsComplete.ShouldBeTrue(report.Failure());
        dconf.Writes.ShouldHaveSingleItem().ShouldBe(["write", "/org/example/key", Value]);
        dconf.Runner.Runs.All(static run => !run.StartInfo.UseShellExecute).ShouldBeTrue();
    }

    [LinuxFact]
    public async Task A_value_that_dconf_prints_in_another_form_fails_and_says_why()
    {
        // Arrange
        using FakeDconf dconf = new() { Print = static _ => "uint32 5" };

        // Act
        var report = await StepRun.Apply(dconf.Step(("/org/example/key", "@u 5")));

        // Assert
        report.Failure().ShouldBe("error: /org/example/key is uint32 5 after the write, not @u 5. Declare the value in the form that dconf read prints.");
    }

    [LinuxFact]
    public async Task A_refused_write_and_a_missing_program_are_reported()
    {
        // Arrange
        using FakeDconf locked = new() { Refusal = new ProcessOutput(1, string.Empty, "error: The key is not writable") };
        using FakeDconf missing = new();
        missing.Uninstall();

        // Act
        var refused = await StepRun.Apply(locked.Step(("/org/example/key", "1")));
        var blocked = await StepRun.Plan(missing.Step(("/org/example/key", "1")));

        // Assert
        refused.Failure().ShouldBe("error: dconf write /org/example/key failed with exit code 1. error: The key is not writable");
        blocked.Reason.ShouldBe("/usr/bin/dconf is not installed.");
    }

    [Theory]
    [InlineData("org/example/key")]
    [InlineData("/org/example/")]
    [InlineData("/org//key")]
    [InlineData("/")]
    [InlineData("-f")]
    [InlineData("/org/a\nb")]
    [InlineData("")]
    public void A_name_that_is_no_key_is_refused(string key)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new DconfDeclaration(new Dictionary<string, string> { [key] = "1" }));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("settings must have keys such as /org/example/key", StringComparison.Ordinal);
    }

    [Fact]
    public void No_key_is_refused()
    {
        // Arrange
        Action create = static () => _ = IdleStep.Of(new DconfDeclaration(new Dictionary<string, string>()));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("settings must have at least one key.", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("-5")]
    [InlineData("0x1f")]
    [InlineData("1.5")]
    [InlineData("-1.5e-3")]
    [InlineData("'a'")]
    [InlineData("\"it's\"")]
    [InlineData("'it\\'s'")]
    [InlineData("'gr\u00fcn'")]
    [InlineData("''")]
    [InlineData("b'bytes'")]
    [InlineData("['a', 'b']")]
    [InlineData("@as []")]
    [InlineData("@a{sv} {}")]
    [InlineData("()")]
    [InlineData("(1,)")]
    [InlineData("(1, 'a')")]
    [InlineData("[('xkb', 'us'), ('xkb', 'de+nodeadkeys')]")]
    [InlineData("{'a': <1>, 'b': <'c'>}")]
    [InlineData("{'a', 1}")]
    [InlineData("<@as []>")]
    [InlineData("uint32 5")]
    [InlineData("just 5")]
    [InlineData("@mi nothing")]
    [InlineData("objectpath '/org/example'")]
    public void A_value_in_text_form_is_accepted(string value)
    {
        // Act
        var step = IdleStep.Of(new DconfDeclaration(new Dictionary<string, string> { ["/org/example/key"] = value }));

        // Assert
        step.Name.ShouldBe("dconf");
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData(" 1")]
    [InlineData("1 ")]
    [InlineData("dark")]
    [InlineData("'dark")]
    [InlineData("'dark\\'")]
    [InlineData("5 5")]
    [InlineData("1; example")]
    [InlineData("$(example)")]
    [InlineData("--help")]
    [InlineData("[1, 2")]
    [InlineData("[1, , 2]")]
    [InlineData("[1 2]")]
    [InlineData("(1")]
    [InlineData("{'a'}")]
    [InlineData("{'a': }")]
    [InlineData("{'a': 1 'b': 2}")]
    [InlineData("{'a': 1")]
    [InlineData("<1")]
    [InlineData("@ 5")]
    [InlineData("@as")]
    [InlineData("uint32")]
    [InlineData("b5")]
    [InlineData("1\n")]
    [InlineData("'a\nb'")]
    [InlineData("'a\0b'")]
    [InlineData(null)]
    public void A_text_that_is_no_value_is_refused(string? value)
    {
        // Arrange
        Action create = () => _ = IdleStep.Of(new DconfDeclaration(new Dictionary<string, string> { ["/org/example/key"] = value! }));

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith("settings./org/example/key must be one value in the text form of GVariant", StringComparison.Ordinal);
    }

    [Fact]
    public void A_value_that_is_nested_too_deeply_or_too_long_is_refused()
    {
        // Arrange
        Action deep = static () => _ = IdleStep.Of(
            new DconfDeclaration(new Dictionary<string, string> { ["/org/example/key"] = new string('[', 10_000) + "1" + new string(']', 10_000) }));
        Action large = static () => _ = IdleStep.Of(new DconfDeclaration(new Dictionary<string, string> { ["/org/example/key"] = $"'{new string('a', 70_000)}'" }));

        // Act
        var first = deep.ShouldThrow<ArgumentException>();
        var second = large.ShouldThrow<ArgumentException>();

        // Assert
        first.Message.ShouldStartWith("settings./org/example/key must be one value", StringComparison.Ordinal);
        second.Message.ShouldStartWith("settings./org/example/key must be one value", StringComparison.Ordinal);
    }
}
