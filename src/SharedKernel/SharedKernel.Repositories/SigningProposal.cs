namespace SharedKernel.Repositories;

/// <summary>Everything that a signed commit will contain.</summary>
/// <param name="Tree">The tree.</param>
/// <param name="Parent">The only parent.</param>
/// <param name="Author">The name and address of the author, and the date unless it is the time of the signature.</param>
/// <param name="Committer">The name and address of the person who signs.</param>
/// <param name="Message">The message.</param>
internal sealed record SigningProposal(string Tree, string Parent, string[] Author, string[] Committer, string Message)
{
    /// <summary>Describes a commit without changes that names an unsigned one. The person who signs is also its author.</summary>
    /// <exception cref="InvalidOperationException">Git cannot read the commit or the identity of the person.</exception>
    public static async Task<SigningProposal> Attest(SigningGit git, string head, CancellationToken cancellationToken)
    {
        var tree = await git.ReadTree(head, cancellationToken).ConfigureAwait(false);
        var committer = await git.ReadCommitter(cancellationToken).ConfigureAwait(false);
        return new SigningProposal(tree, head, committer, committer, $"chore: attest {head}\n");
    }

    /// <summary>
    /// Describes the commit that replaces a branch: the tree of its tip, the author of its first commit, the subject of that
    /// commit, and then the subject and body of every commit.
    /// </summary>
    /// <param name="git">Reads the commits.</param>
    /// <param name="parent">The commit that the branch starts from.</param>
    /// <param name="first">The first commit of the branch.</param>
    /// <param name="tip">The tip of the branch.</param>
    /// <param name="cancellationToken">Cancels the run.</param>
    /// <exception cref="InvalidOperationException">Git cannot read the commits or the identity of the person.</exception>
    public static async Task<SigningProposal> Read(SigningGit git, string parent, string first, string tip, CancellationToken cancellationToken)
    {
        var range = parent + ".." + tip;
        var tree = await git.ReadTree(tip, cancellationToken).ConfigureAwait(false);
        var author = await git.Read(["log", "-1", "--format=%an%x00%ae%x00%aI", first], cancellationToken).ConfigureAwait(false);
        var subject = await git.Read(["log", "-1", "--format=%s", first], cancellationToken).ConfigureAwait(false);
        var subjects = await git.Read(["log", "--reverse", "--format=- %s", range], cancellationToken).ConfigureAwait(false);
        var bodies = await git.Read(["log", "--reverse", "--format=%b", range], cancellationToken).ConfigureAwait(false);
        var committer = await git.ReadCommitter(cancellationToken).ConfigureAwait(false);
        return author.Split('\0') is [_, _, _] fields
            ? new SigningProposal(tree, parent, fields, committer, $"{subject}\n\n{subjects}\n\n{bodies}\n")
            : throw new InvalidOperationException("Git returned an invalid author.");
    }

    /// <summary>Returns whether a commit has the proposed tree, parent, author and message. Its committer can be another one.</summary>
    public async Task<bool> IsContentOf(SigningGit git, string commit, CancellationToken cancellationToken)
    {
        var text = await git.Read(["log", "-1", "--format=%T%x00%P%x00%e%x00%an%x00%ae%x00%aI%x00%B", commit], cancellationToken).ConfigureAwait(false);
        return text.Split('\0') is [var tree, var parent, "", var name, var email, var date, var message]
            && tree == Tree && parent == Parent && name == Author[0] && email == Author[1] && (Author.Length < 3 || date == Author[2])
            && message.TrimEnd('\r', '\n') == Message.TrimEnd('\r', '\n');
    }

    /// <summary>Returns whether a commit names the proposed committer.</summary>
    public async Task<bool> HasCommitterOf(SigningGit git, string commit, CancellationToken cancellationToken) =>
        await git.Read(["log", "-1", "--format=%cn%x00%ce", commit], cancellationToken).ConfigureAwait(false) == string.Join('\0', Committer);
}
