using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Runs a probe command under the credentials options and returns its transcript.</summary>
internal static class CustodyProbe
{
    /// <summary>Runs <c>probe</c>, which prints whether <c>FIXTURE_TOKEN</c> has a value and how long it is, never the value.</summary>
    internal static async Task<(int Code, string Output, string Error)> Run(CustodyStore store, params string[] options)
    {
        var probe = new Command("probe");
        probe.SetAction(async (parsed, token) =>
        {
            var credential = SiteCustody.Read("FIXTURE_TOKEN");
            await parsed.InvocationConfiguration.Output.WriteAsync($"{(credential is null ? "absent" : "present")} {credential?.Length}\n".AsMemory(), token);
            return 0;
        });
        var root = new RootCommand { probe };
        new CustodyOptions().Attach(root, store.Tools);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var code = await root.Parse(["probe", .. options]).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        return (code, output.ToString().ReplaceLineEndings("\n"), error.ToString().ReplaceLineEndings("\n"));
    }

    /// <summary>Runs a <c>probe</c> whose own action is synchronous and prints nothing.</summary>
    internal static async Task<int> RunSynchronous(CustodyStore store)
    {
        var probe = new Command("probe");
        probe.SetAction(static _ => 7);
        var root = new RootCommand { probe };
        new CustodyOptions().Attach(root, store.Tools);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        return await root.Parse(["probe"]).InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
    }
}
