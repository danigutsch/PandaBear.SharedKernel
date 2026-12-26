using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>A symbolic link that the home directory should have.</summary>
/// <param name="Descent">The way to the link.</param>
/// <param name="Text">What the link holds.</param>
internal sealed record HomeLinkWrite(HomeDescent Descent, string Text)
{
    /// <summary>Returns the change that the link needs, or <see langword="null"/>.</summary>
    /// <exception cref="InvalidOperationException">Another entry has the name, which is kept, or the system is Windows.</exception>
    public PlannedChange? Plan()
    {
        if (OperatingSystem.IsWindows())
        {
            throw new InvalidOperationException("Links and aliases need Linux or macOS.");
        }

        using var location = HomeLocation.Find(Descent);
        return location is not null && Exists(location.Path)
            ? null
            : StepGuard.Change($"link {Descent.Target} to {Text}", ChangePrivilege.Unprivileged, Apply);
    }

    private Task Apply(CancellationToken cancellationToken)
    {
        using var location = HomeLocation.Create(Descent);
        if (!Exists(location.Path))
        {
            File.CreateSymbolicLink(location.Path, Text);
        }

        return Task.CompletedTask;
    }

    private bool Exists(string path)
    {
        // WHY: LinkTarget does not follow the link, so a dangling one counts as an entry too.
        var target = new FileInfo(path).LinkTarget;
        return target == Text || (target is null && !Path.Exists(path)
            ? false
            : throw new InvalidOperationException("Another entry has the name of the link, and was kept. Move it away first."));
    }
}
