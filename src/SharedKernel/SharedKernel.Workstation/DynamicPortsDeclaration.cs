namespace SharedKernel.Workstation;

/// <summary>The TCP ports that Windows gives to outgoing connections, and from which WinNAT reserves blocks.</summary>
/// <param name="start">The first port, from 1025.</param>
/// <param name="count">How many ports there are, from 255.</param>
public sealed class DynamicPortsDeclaration(int start, int count)
{
    private const int MinStart = 1025;
    private const int MinCount = 255;
    private const int PortCount = 65536;

    /// <summary>Gets the first port.</summary>
    public int Start { get; } = start;

    /// <summary>Gets how many ports there are.</summary>
    public int Count { get; } = count;

    /// <summary>Gets why the declaration is invalid, or <see langword="null"/>.</summary>
    internal string? Problem => Start is < MinStart or >= PortCount ? "start must be a port from 1025."
        : Count < MinCount || Count > PortCount - Start ? "count must be at least 255, and the last port at most 65535."
        : null;
}
