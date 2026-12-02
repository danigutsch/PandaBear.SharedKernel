using System.Text;

namespace SharedKernel.Secrets.Tool.Tests;

/// <summary>Exercises the SOPS editor handoff in a private memory-backed fixture.</summary>
[Trait(TestTraitNames.CapabilityName, "Secrets")]
public sealed class BufferEditorTests
{
    [Theory(SkipType = typeof(MemoryRoot), SkipUnless = nameof(MemoryRoot.Available), Skip = "The handoff requires a memory-backed file system.")]
    [InlineData(true)]
    [InlineData(false)]
    public void The_editor_reads_on_request_and_only_replaces_the_file_on_save(bool save)
    {
        // Arrange
        using var root = MemoryRoot.Create();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(root.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string file = Path.Combine(root.Path, "buffer");
        File.WriteAllText(file, "initial text\n");
        string? original = null;

        // Act
        int result = BufferEditor.Run(file, root.Path, root.Path, true, (_, reveal) =>
        {
            original = reveal();
            return save ? "new\n" : null;
        });

        // Assert
        result.ShouldBe(SecretsExitCodes.Success);
        original.ShouldBe("initial text\n");
        File.ReadAllText(file).ShouldBe(save ? "new\n" : "initial text\n");
    }

    [Theory(SkipType = typeof(MemoryRoot), SkipUnless = nameof(MemoryRoot.Available), Skip = "The handoff requires a memory-backed file system.")]
    [InlineData("link")]
    [InlineData("permissions")]
    [InlineData("outside")]
    [InlineData("home")]
    [InlineData("redirected")]
    [InlineData("invalid-encoding")]
    [InlineData("empty")]
    [InlineData("oversize")]
    public void Invalid_context_or_content_preserves_the_original(string scenario)
    {
        // Arrange
        using var root = MemoryRoot.Create();
        using var other = MemoryRoot.Create();
        const UnixFileMode owner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(root.Path, scenario == "permissions" ? owner | UnixFileMode.OtherExecute : owner);
        }

        string file = Path.Combine(scenario == "outside" ? other.Path : root.Path, "buffer");
        byte[] expected = scenario switch
        {
            "invalid-encoding" => [0xff],
            "empty" => [],
            _ => Encoding.UTF8.GetBytes("initial"),
        };
        File.WriteAllBytes(file, expected);
        var input = file;
        if (scenario == "link")
        {
            input = File.CreateSymbolicLink(Path.Combine(root.Path, "link"), file).FullName;
        }

        // Act
        int result = BufferEditor.Run(input, root.Path, scenario == "home" ? other.Path : root.Path, scenario != "redirected",
            (_, reveal) => scenario == "oversize" ? new string('x', 16 * 1024 * 1024 + 1) : reveal());

        // Assert
        result.ShouldBe(SecretsExitCodes.Failure);
        File.ReadAllBytes(file).ShouldBe(expected);
    }

    [Theory(SkipType = typeof(MemoryRoot), SkipUnless = nameof(MemoryRoot.Available), Skip = "The handoff requires a Linux memory-backed file system.")]
    [InlineData(0)]
    [InlineData(16777217)]
    public void Reveal_rechecks_the_current_buffer_length_before_reading(int size)
    {
        // Arrange
        using var root = MemoryRoot.Create();
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(root.Path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }

        string file = Path.Combine(root.Path, "buffer");
        File.WriteAllText(file, "initial text");

        // Act
        int result = BufferEditor.Run(file, root.Path, root.Path, true, (_, reveal) =>
        {
            // A native writer can change the held Unix file independently of .NET's FileShare flags.
            var request = new ToolRequest("/usr/bin/truncate", ["-s", size.ToString(System.Globalization.CultureInfo.InvariantCulture), file]);
            using var resize = new SystemToolRunner().Run(request, TestContext.Current.CancellationToken).GetAwaiter().GetResult();
            resize.ExitCode.ShouldBe(0);
            _ = reveal();
            return "replacement";
        });

        // Assert
        result.ShouldBe(SecretsExitCodes.Failure);
        new FileInfo(file).Length.ShouldBe(size);
    }
}
