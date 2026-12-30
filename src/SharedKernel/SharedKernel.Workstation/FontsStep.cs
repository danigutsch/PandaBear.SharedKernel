using SharedKernel.Convergence;

namespace SharedKernel.Workstation;

/// <summary>Registers the declared fonts for a Windows account. It downloads no font and removes no entry.</summary>
/// <param name="declaration">The fonts.</param>
/// <param name="home">The absolute home directory.</param>
/// <param name="store">The registered fonts.</param>
internal sealed class FontsStep(FontsDeclaration declaration, string home, IFontStore store) : IConvergenceStep
{
    /// <inheritdoc />
    public string Name => "fonts";

    /// <inheritdoc />
    public async Task<StepObservation> Observe(CancellationToken cancellationToken) => await StepGuard.Observe(() => Task.FromResult(StepGuard.Planned(
    [
        .. declaration.Files.Where(file => !IsRegistered(file)).Select(file => StepGuard.Change($"register the font {file}", ChangePrivilege.Unprivileged, _ =>
        {
            Register(file);
            return Task.CompletedTask;
        })),
    ]))).ConfigureAwait(false);

    private bool IsRegistered(string file) => FullPath(file).Equals(store.Registered(FontsDeclaration.EntryName(file)), StringComparison.OrdinalIgnoreCase);

    private void Register(string file)
    {
        var path = FullPath(file);

        // WHY: A plan cannot require the file, because the same run can still have to download it.
        if (!File.Exists(path))
        {
            throw new InvalidOperationException($"{path} does not exist. Install the font first.");
        }

        store.Register(FontsDeclaration.EntryName(file), path);
        if (!IsRegistered(file))
        {
            throw new InvalidOperationException($"Windows did not keep the font {file}.");
        }
    }

    private string FullPath(string file) => Path.GetFullPath(Path.Join(home, file));
}
