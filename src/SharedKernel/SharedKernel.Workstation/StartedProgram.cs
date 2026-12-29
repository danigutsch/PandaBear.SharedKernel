namespace SharedKernel.Workstation;

/// <summary>A program that was started and goes on without this process.</summary>
/// <param name="hasEnded">Reports whether it has ended.</param>
/// <param name="release">Releases the handle. The program goes on.</param>
internal sealed class StartedProgram(Func<bool> hasEnded, Action release) : IDisposable
{
    /// <summary>Gets whether the program has ended.</summary>
    public bool HasEnded => hasEnded();

    /// <inheritdoc />
    public void Dispose() => release();
}
