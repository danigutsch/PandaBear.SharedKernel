using System.Runtime.Versioning;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests that <see cref="EnginePipePin"/> reads the known servers as the helper does, and never replaces a line.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
[SupportedOSPlatform("linux")]
public sealed class EnginePipePinTests
{
    private static readonly string Key = EnginePipeScenario.Ecdsa(1);

    /// <summary>Gets texts in which the helper finds the key of the server first.</summary>
    public static TheoryData<string> Pinned =>
    [
        $"{EnginePipeScenario.Server} {Key}\n",
        $"{EnginePipeScenario.Server} {Key} a comment\r\n",
        $"# {EnginePipeScenario.Server} {EnginePipeScenario.Ecdsa(2)}\n\nother,{EnginePipeScenario.Server} {Key}",
        $"{EnginePipeScenario.Server} {Key}\n{EnginePipeScenario.Server} ssh-ed25519 {SshKeys.Ed25519(1)}\n",
    ];

    /// <summary>Gets texts in which the helper finds no key of the server, and what a new line needs before it.</summary>
    public static TheoryData<string, string> Missing => new()
    {
        { string.Empty, string.Empty },
        { $"other.example.invalid {EnginePipeScenario.Ecdsa(2)}", "\n" },
        { $"127.0.0.1 {EnginePipeScenario.Ecdsa(2)}\n", string.Empty },
        { $"[127.0.0.1]:22222 {EnginePipeScenario.Ecdsa(2)}\n", string.Empty },
    };

    /// <summary>Gets texts that make the helper use another key, or no key, and the reason.</summary>
    public static TheoryData<string, string> Refused => new()
    {
        { $"{EnginePipeScenario.Server} {EnginePipeScenario.Ecdsa(2)}\n", "does not have the ECDSA key" },
        { $"{EnginePipeScenario.Server} ssh-ed25519 {SshKeys.Ed25519(1)}\n{EnginePipeScenario.Server} {Key}\n", "does not have the ECDSA key" },
        { $"@cert-authority {EnginePipeScenario.Server} {Key}\n", "does not have the ECDSA key" },
        { $"{EnginePipeScenario.Server} {Key} a longer comment\n", "does not have the ECDSA key" },
        { $"{EnginePipeScenario.Server}\n", "does not have the ECDSA key" },
        { $"@revoked * {Key}\n", "revokes a key" },
        { $"# {new string('x', 70_000)}\n", "a line of more than 64 KiB" },
    };

    [LinuxTheory]
    [MemberData(nameof(Pinned))]
    public async Task A_first_line_with_the_key_is_a_pin(string text)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var pin = scenario.Knows(text).Pin();

        // Act
        await pin.Add(Key, TestContext.Current.CancellationToken);

        // Assert
        scenario.Windows.Installed(EnginePipeScenario.KnownHosts).ShouldBe(text);
    }

    [LinuxTheory]
    [MemberData(nameof(Missing))]
    public async Task A_missing_pin_is_added_after_the_other_lines(string text, string separator)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var pin = scenario.Knows(text).Pin();

        // Act
        await pin.Add(Key, TestContext.Current.CancellationToken);

        // Assert
        scenario.Windows.Installed(EnginePipeScenario.KnownHosts).ShouldBe($"{text}{separator}{EnginePipeScenario.Server} {Key}\n");
    }

    [LinuxTheory]
    [MemberData(nameof(Refused))]
    public async Task A_line_that_misleads_the_helper_blocks_and_is_kept(string text, string reason)
    {
        // Arrange
        using EnginePipeScenario scenario = new();
        var pin = scenario.Knows(text).Pin();

        // Act
        var exception = await Record.ExceptionAsync(async () => await pin.Add(Key, TestContext.Current.CancellationToken));

        // Assert
        exception.ShouldBeOfType<InvalidOperationException>().Message.ShouldContain(reason, StringComparison.Ordinal);
        scenario.Windows.Installed(EnginePipeScenario.KnownHosts).ShouldBe(text);
    }
}
