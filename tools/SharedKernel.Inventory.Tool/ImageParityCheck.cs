using SharedKernel.IO;

namespace SharedKernel.Inventory.Tool;

/// <summary>Checks every stack directory under the declared root against the standby parity contract, without contacting any host. A stack without a compose file fails unless it is declared as holding configuration only, with a reason.</summary>
internal sealed class ImageParityCheck(string directory, ImageParitySection section, SmokeReport report)
{
    /// <summary>Prints one verdict per finding, or one pass per stack that satisfies the contract. A root with no stack is a failure.</summary>
    internal async Task Run(CancellationToken ct)
    {
        List<string> stacks;
        IReadOnlyDictionary<string, int> majors = new Dictionary<string, int>();
        try
        {
            stacks = Stacks();
            if (section.Catalog is { } catalog)
            {
                majors = ImageCatalogMajors.Read(await EndpointFiles.ReadText(directory, catalog.File, ct).ConfigureAwait(false), catalog);
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or FormatException)
        {
            await report.Add(SmokeVerdict.Unproven($"the stacks or the catalog cannot be read. {(ex is InvalidOperationException ? "A symbolic link is not followed." : ex.Message)}")).ConfigureAwait(false);
            return;
        }

        if (stacks.Count == 0)
        {
            await report.Add(SmokeVerdict.Unproven($"{section.ComposeRoot}: no stack directory found, so nothing is proven")).ConfigureAwait(false);
        }

        foreach (var stack in stacks)
        {
            await Judge(stack, majors, ct).ConfigureAwait(false);
        }
    }

    private async Task Judge(string stackPath, IReadOnlyDictionary<string, int> majors, CancellationToken ct)
    {
        var name = stackPath[(stackPath.LastIndexOf('/', StringComparison.Ordinal) + 1)..];
        if (!ImageParityStack.HasCompose(directory, stackPath))
        {
            var allowance = section.ConfigOnly.FirstOrDefault(entry => entry.Name == name);
            await report.Add(allowance is null ? SmokeVerdict.Fail($"{name}: no compose.yaml") : SmokeVerdict.Pass($"{name} (config only: {allowance.Reason})")).ConfigureAwait(false);
            return;
        }

        var findings = await ImageParityStack.Check(directory, stackPath, section, majors, ct).ConfigureAwait(false);
        if (findings.Count == 0)
        {
            await report.Add(SmokeVerdict.Pass(name)).ConfigureAwait(false);
        }

        foreach (var finding in findings)
        {
            await report.Add(SmokeVerdict.Fail($"{finding.Where}: {finding.Error}")).ConfigureAwait(false);
        }
    }

    private List<string> Stacks()
    {
        var root = RepositoryPath.Parse(section.ComposeRoot).ResolveUnder(directory);
        var names = new List<string>();
        foreach (var entry in ImageDirectories.Entries(root, section.ComposeRoot))
        {
            if (entry is DirectoryInfo)
            {
                names.Add($"{section.ComposeRoot}/{entry.Name}");
            }
        }

        return names;
    }
}
