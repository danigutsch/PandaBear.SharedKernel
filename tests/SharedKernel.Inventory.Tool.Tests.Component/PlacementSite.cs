namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Writes a synthetic placement declaration and runs <c>placement</c> over it.</summary>
internal static class PlacementSite
{
    /// <summary>The three hosts of the synthetic site.</summary>
    internal const string Hosts = "hosts: {storage: alpha, general: beta, appliance: gamma}";

    /// <summary>Creates a declaration.</summary>
    /// <param name="facts">The rows of the facts section, each as <c>  name: {fact: value}</c> on its own line.</param>
    /// <param name="declared">The declared section as YAML, for example a flow sequence.</param>
    /// <param name="mode">The mode line, or an empty text for none.</param>
    internal static string Document(string facts, string declared = "[]", string mode = "mode: unconstrained")
        => $"version: 1\n{mode}\n{Hosts}\nfacts:\n{facts}\ndeclared: {declared}\n";

    /// <summary>Creates one row of facts.</summary>
    /// <param name="name">The service.</param>
    /// <param name="flow">The facts as a YAML flow mapping.</param>
    internal static string Row(string name, string flow) => $"  {name}: {flow}\n";

    /// <summary>Creates a declared service in a flow sequence.</summary>
    /// <param name="name">The service.</param>
    /// <param name="host">The host.</param>
    /// <param name="extra">More fields, each starting with a comma.</param>
    internal static string Declares(string name, string host, string extra = "") => $"{{service: {name}, host: {host}, source: apps{extra}}}";

    /// <summary>Runs a <c>placement</c> verb over a declaration.</summary>
    /// <param name="document">The declaration text.</param>
    /// <param name="args">The verb and its options, without <c>--site</c>.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> Run(string document, params string[] args)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Join(directory.Path, "placement.yml");
        await File.WriteAllTextAsync(path, document, TestContext.Current.CancellationToken);
        var run = await InventoryCommandHarness.Invoke(["placement", .. args, "--site", path]);
        run.Output.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        run.Error.ShouldNotContain(directory.Path, StringComparison.Ordinal);
        return run;
    }

    /// <summary>Asks for the answer of one service whose facts are given.</summary>
    /// <param name="flow">The facts as a YAML flow mapping.</param>
    /// <param name="mode">The mode.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> Advise(string flow, string mode = "unconstrained")
        => await Run(Document(Row("svc", flow)), "advise", "--service", "svc", "--mode", mode);

    /// <summary>Checks one declared service whose facts are given.</summary>
    /// <param name="flow">The facts as a YAML flow mapping.</param>
    /// <param name="host">The declared host.</param>
    /// <param name="mode">The mode.</param>
    /// <param name="extra">More declared fields, each starting with a comma.</param>
    internal static async Task<(int ExitCode, string Output, string Error)> Check(string flow, string host, string mode = "unconstrained", string extra = "")
        => await Run(Document(Row("svc", flow), $"[{Declares("svc", host, extra)}]"), "check", "--mode", mode);
}
