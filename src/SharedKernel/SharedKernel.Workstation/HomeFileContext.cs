namespace SharedKernel.Workstation;

/// <summary>What a kind makes the content of a target from.</summary>
/// <param name="home">The home directory.</param>
/// <param name="file">The declared file.</param>
/// <param name="source">The content of the source.</param>
/// <param name="installed">The content of the target, or <see langword="null"/> when it does not exist.</param>
/// <exception cref="ArgumentNullException"><paramref name="home"/> or <paramref name="file"/> is <see langword="null"/>.</exception>
public sealed class HomeFileContext(string home, HomeFile file, ReadOnlyMemory<byte> source, ReadOnlyMemory<byte>? installed)
{
    /// <summary>Gets the home directory.</summary>
    public string Home { get; } = home ?? throw new ArgumentNullException(nameof(home));

    /// <summary>Gets the declared file.</summary>
    public HomeFile File { get; } = file ?? throw new ArgumentNullException(nameof(file));

    /// <summary>Gets the content of the source.</summary>
    public ReadOnlyMemory<byte> Source { get; } = source;

    /// <summary>Gets the content of the target, or <see langword="null"/> when it does not exist.</summary>
    public ReadOnlyMemory<byte>? Installed { get; } = installed;
}
