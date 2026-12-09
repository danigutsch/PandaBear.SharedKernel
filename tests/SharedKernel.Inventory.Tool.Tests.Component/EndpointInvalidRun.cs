namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs one command on a declaration whose transport fails the test if it is ever opened.</summary>
internal static class EndpointInvalidRun
{
    /// <summary>Runs <paramref name="kind"/> and returns its result and how many transports it opened.</summary>
    /// <param name="kind"><c>certificates</c>, <c>listeners</c> or <c>links</c>.</param>
    /// <param name="declaration">The declaration to write.</param>
    internal static async Task<((int ExitCode, string Output) Result, int Transports)> Run(string kind, string declaration)
    {
        using var f = new EndpointsFixture { Transport = static () => throw new InvalidOperationException("no transport may open") };
        var result = await f.Run(kind, declaration);
        return (result, f.Transports);
    }
}
