namespace SharedKernel.Repositories;

/// <summary>The author and message of the commit that replaces a branch.</summary>
/// <param name="Author">The name, address and date of the author of the first commit.</param>
/// <param name="Message">The subject of the first commit, then the subject and body of every commit.</param>
internal sealed record SigningProposal(string[] Author, string Message)
{
    /// <summary>Reads the commits of the branch.</summary>
    /// <param name="git">Reads the commits.</param>
    /// <param name="first">The first commit.</param>
    /// <param name="range">The range of all commits.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">Git cannot read the commits.</exception>
    public static async Task<SigningProposal> Read(SigningGit git, string first, string range, CancellationToken cancellationToken)
    {
        var author = await git.Read(["log", "-1", "--format=%an%x00%ae%x00%aI", first], cancellationToken).ConfigureAwait(false);
        var subject = await git.Read(["log", "-1", "--format=%s", first], cancellationToken).ConfigureAwait(false);
        var subjects = await git.Read(["log", "--reverse", "--format=- %s", range], cancellationToken).ConfigureAwait(false);
        var bodies = await git.Read(["log", "--reverse", "--format=%b", range], cancellationToken).ConfigureAwait(false);
        return author.Split('\0') is [_, _, _] fields
            ? new SigningProposal(fields, $"{subject}\n\n{subjects}\n\n{bodies}\n")
            : throw new InvalidOperationException("Git returned an invalid author.");
    }
}
