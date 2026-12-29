namespace SharedKernel.Workstation;

/// <summary>How Tailscale runs on a Windows host.</summary>
/// <param name="unattended">Whether it stays connected while nobody is signed in, which must be <see langword="true"/>. Without the declaration it keeps its mode.</param>
public sealed class TailscaleDeclaration(bool unattended)
{
    /// <summary>Gets whether Tailscale stays connected while nobody is signed in.</summary>
    public bool Unattended { get; } = unattended;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => Unattended ? null : "unattended must be true. Remove the section to leave the mode as it is.";
}
