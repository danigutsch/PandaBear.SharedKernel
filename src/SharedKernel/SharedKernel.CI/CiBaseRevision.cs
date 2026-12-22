using System.Text.RegularExpressions;

namespace SharedKernel.CI;

/// <summary>Resolves the revision that the change selection compares a run with, from the event that started it.</summary>
public static partial class CiBaseRevision
{
    /// <summary>
    /// Returns the base revision of a run: the first parent of the merge commit for a pull request, the commit before the push for a
    /// push, the base of the merge group for a merge group, and an empty text for anything else, which selects every test project.
    /// </summary>
    /// <param name="machine">Runs Git.</param>
    /// <param name="root">The checkout that holds the merge commit of a pull request.</param>
    /// <param name="eventName">The event name, such as <c>pull_request</c>, <c>push</c> or <c>merge_group</c>.</param>
    /// <param name="pushBefore">The <c>before</c> commit of the push event, or an empty text.</param>
    /// <param name="mergeGroupBase">The base commit of the merge group event, or an empty text.</param>
    /// <param name="ct">Cancels the Git run.</param>
    /// <returns>A commit object id, or an empty text.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The event name is blank.</exception>
    /// <exception cref="InvalidDataException">The event supplies a revision that is not a hexadecimal object id.</exception>
    /// <exception cref="InvalidOperationException">Git failed to find the first parent.</exception>
    public static async Task<string> Resolve(
        CiMachine machine, string root, string eventName, string pushBefore, string mergeGroupBase, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(root);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventName);
        ArgumentNullException.ThrowIfNull(pushBefore);
        ArgumentNullException.ThrowIfNull(mergeGroupBase);

        var revision = string.Empty;
        if (string.Equals(eventName, "pull_request", StringComparison.Ordinal))
        {
            var firstParent = await machine.RunGit(["rev-parse", "--verify", "HEAD^1"], root, ct).ConfigureAwait(false);
            revision = firstParent.Trim();
        }
        else if (string.Equals(eventName, "push", StringComparison.Ordinal))
        {
            revision = pushBefore;
        }
        else if (string.Equals(eventName, "merge_group", StringComparison.Ordinal))
        {
            revision = mergeGroupBase;
        }

        return revision.Length == 0 || ObjectId().IsMatch(revision)
            ? revision
            : throw new InvalidDataException("The base revision is not a hexadecimal object id.");
    }

    [GeneratedRegex(@"\A(?:[0-9a-f]{40}|[0-9a-f]{64})\z", RegexOptions.CultureInvariant)]
    private static partial Regex ObjectId();
}
