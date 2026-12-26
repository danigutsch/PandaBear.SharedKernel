namespace SharedKernel.Repositories;

/// <summary>The directories of a repository that whoever wrote the commits can also write.</summary>
/// <param name="directories">
/// Full paths of the working tree and the Git directories of a checkout. For a path in a <c>.git</c> directory, such as that
/// of a linked worktree or a submodule, the checkout around that directory counts, too.
/// </param>
internal sealed class SigningDirectories(params IEnumerable<string> directories)
{
    private readonly string[] _roots = SigningHost.FindRoots(directories);

    /// <summary>
    /// Finds the directories around a path without Git, so that not even the first Git is a program of the repository.
    /// </summary>
    /// <exception cref="IOException">The path has too many links.</exception>
    public static SigningDirectories Around(string directory) => new([directory, .. SigningHost.FindCheckouts(directory)]);

    /// <summary>
    /// Returns whether a path is outside the repository, also with every link on the way to it. A path that cannot be
    /// resolved is not.
    /// </summary>
    public bool IsOutside(string path) => SigningHost.IsOutside(path, _roots);

    /// <summary>
    /// Refuses a file that the configuration of the person names inside the repository, also when only a link on the way to
    /// it is inside.
    /// </summary>
    /// <param name="setting">The name of the setting.</param>
    /// <param name="path">The fully qualified path.</param>
    /// <exception cref="InvalidOperationException">The path reaches into the repository, or it cannot be resolved.</exception>
    public void RequireOutside(string setting, string path)
    {
        if (!IsOutside(path))
        {
            throw new InvalidOperationException(
                $"{setting} names a file inside the repository, which whoever wrote the commits can replace, or a path that cannot be resolved. Keep the file outside of it.");
        }
    }
}
