namespace SharedKernel.Workstation;

/// <summary>The libvirt networks that are kept but not run.</summary>
/// <param name="connection">The local system connection, <c>&lt;driver&gt;:///system</c>, such as <c>qemu:///system</c>.</param>
/// <param name="stopped">The names of the networks that are stopped and do not start by themselves, at least one. A name that libvirt does not know is ignored.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
public sealed class LibvirtNetworksDeclaration(string connection, IReadOnlyList<string> stopped)
{
    private const string LocalSystem = ":///system";

    /// <summary>Gets the local system connection.</summary>
    public string Connection { get; } = connection ?? throw new ArgumentNullException(nameof(connection));

    /// <summary>Gets the names of the networks that are stopped and do not start by themselves.</summary>
    public IReadOnlyList<string> Stopped { get; } = stopped ?? throw new ArgumentNullException(nameof(stopped));

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem
    {
        get
        {
            var isLocal = Connection.EndsWith(LocalSystem, StringComparison.Ordinal)
                && Connection.Length > LocalSystem.Length
                && Connection[..^LocalSystem.Length].All(char.IsAsciiLetterLower);
            if (!isLocal)
            {
                return "connection must be a local system connection, such as qemu:///system.";
            }

            return Stopped.Count == 0
                ? "stopped must name at least one network."
                : DeclarationRules.Entries(Stopped, "stopped", "the name of a network", static name => DeclarationRules.IsName(name, ".-_"));
        }
    }
}
