namespace SharedKernel.CodeMetrics;

/// <summary>Divides the projects of a scan over processes that run at the same time.</summary>
internal static class ScanGroups
{
    /// <summary>Returns the projects that each process measures in turn.</summary>
    /// <param name="measured">The path and the target framework of each project.</param>
    /// <param name="processes">The highest number of groups.</param>
    /// <returns>The groups.</returns>
    public static IReadOnlyList<IReadOnlyList<(string Project, string Framework)>> Split(
        IReadOnlyCollection<(string Project, string Framework)> measured, int processes)
    {
        // WHY: a build writes the static web assets of each project that it references too, so two builds at once can need the same file.
        var assets = measured.Where(static item => RestoredProject.UsesStaticWebAssets(item.Project)).ToArray();
        var others = measured.Except(assets).ToArray();
        if (processes == 1 || others.Length == 0)
        {
            return [[.. assets, .. others]];
        }

        var groups = assets.Length == 0 ? processes : processes - 1;
        var split = others.Select(static (item, index) => (item, index)).GroupBy(entry => entry.index % groups, static entry => entry.item)
            .Select(static group => (IReadOnlyList<(string, string)>)[.. group]);
        return assets.Length == 0 ? [.. split] : [assets, .. split];
    }
}
