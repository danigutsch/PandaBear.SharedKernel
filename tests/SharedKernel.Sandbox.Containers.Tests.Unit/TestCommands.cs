namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Commands for the tests.</summary>
internal static class TestCommands
{
    /// <summary>An image pinned by a digest.</summary>
    public const string Image = "example.com/tools@sha256:0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef";

    /// <summary>A valid command.</summary>
    public static SandboxCommand Valid { get; } = new(Image, ["tool", "--flag", "two words"], "/data/work", "/data/home");
}
