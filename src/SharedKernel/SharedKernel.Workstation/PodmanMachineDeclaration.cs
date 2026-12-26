namespace SharedKernel.Workstation;

/// <summary>The Podman that runs its containers in a virtual machine of the account.</summary>
/// <param name="program">The absolute path of <c>podman</c>.</param>
/// <exception cref="ArgumentNullException"><paramref name="program"/> is <see langword="null"/>.</exception>
public sealed class PodmanMachineDeclaration(string program)
{
    /// <summary>Gets the absolute path of <c>podman</c>.</summary>
    public string Program { get; } = program ?? throw new ArgumentNullException(nameof(program));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => DeclarationRules.IsAbsolutePath(Program) ? null : "program must be the absolute path of podman.";
}
