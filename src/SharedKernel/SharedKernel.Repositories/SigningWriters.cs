namespace SharedKernel.Repositories;

/// <summary>Where a signing run writes.</summary>
/// <param name="output">Receives what is signed.</param>
/// <param name="error">Receives why the run was refused.</param>
/// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
internal sealed class SigningWriters(TextWriter output, TextWriter error)
{
    /// <summary>Gets the writer that receives what is signed.</summary>
    public TextWriter Output { get; } = output ?? throw new ArgumentNullException(nameof(output));

    /// <summary>Gets the writer that receives why the run was refused.</summary>
    public TextWriter Error { get; } = error ?? throw new ArgumentNullException(nameof(error));
}
