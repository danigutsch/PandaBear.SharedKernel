namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Assertions on the exit code and transcript of an <c>authentik</c> command that refused.</summary>
internal static class AuthentikShouldExtensions
{
    /// <summary>Verifies that the command failed because Authentik did not confirm the declared state.</summary>
    /// <param name="result">The recorded outcome.</param>
    public static void ShouldNotConfirm(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("did not confirm the declared state", StringComparison.Ordinal);
    }

    /// <summary>Verifies that the command rejected the site declaration as invalid.</summary>
    /// <param name="result">The recorded outcome.</param>
    public static void ShouldRejectSiteDeclaration(this (int ExitCode, string Output) result)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("Invalid Authentik site declaration", StringComparison.Ordinal);
    }

    /// <summary>Verifies that the command refused the calling account and said only why.</summary>
    /// <param name="result">The recorded outcome.</param>
    /// <param name="reason">The whole transcript, apart from surrounding white space.</param>
    public static void ShouldRefuseCaller(this (int ExitCode, string Output) result, string reason)
    {
        result.ExitCode.ShouldBe(2);
        result.Output.Trim().ShouldBe(reason);
    }
}
