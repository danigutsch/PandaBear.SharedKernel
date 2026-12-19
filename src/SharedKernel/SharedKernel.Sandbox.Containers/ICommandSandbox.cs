namespace SharedKernel.Sandbox.Containers;

/// <summary>Runs commands that are not trusted, each in a fresh environment that is removed afterwards.</summary>
public interface ICommandSandbox
{
    /// <summary>Makes an image available, so that a later <see cref="Run"/> needs no registry.</summary>
    /// <param name="image">The container image, pinned by a SHA-256 digest.</param>
    /// <param name="cancellationToken">The token that cancels the download.</param>
    /// <returns>A task that ends when the image is available.</returns>
    /// <exception cref="ArgumentException"><paramref name="image"/> is not pinned by a digest.</exception>
    /// <exception cref="InvalidOperationException">The sandbox does not work, or the image cannot be downloaded.</exception>
    /// <exception cref="OperationCanceledException">The download was canceled.</exception>
    Task Prepare(string image, CancellationToken cancellationToken);

    /// <summary>Runs a command and waits for it. A command that fails or reaches its time limit is a result and not an exception.</summary>
    /// <param name="command">The command.</param>
    /// <param name="cancellationToken">The token that stops the command.</param>
    /// <returns>How the command ended.</returns>
    /// <exception cref="ArgumentException">The command is not valid.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="command"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The sandbox does not work, so nothing is known about the command. The command never runs outside of it.</exception>
    /// <exception cref="OperationCanceledException">The command was canceled and stopped.</exception>
    Task<SandboxResult> Run(SandboxCommand command, CancellationToken cancellationToken);
}
