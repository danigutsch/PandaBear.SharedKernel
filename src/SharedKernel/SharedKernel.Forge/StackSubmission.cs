using System.Globalization;

namespace SharedKernel.Forge;

/// <summary>Pushes the branches of a new stack and opens the pull requests that are missing.</summary>
internal static class StackSubmission
{
    /// <summary>Opens a pull request for each branch that has none, the first onto <paramref name="trunk"/> and each other onto the branch before it.</summary>
    /// <exception cref="ArgumentException"><paramref name="branches"/> is empty, repeats a branch, or names the trunk.</exception>
    /// <exception cref="ForgeException">The forge refuses a request or does not answer.</exception>
    /// <exception cref="GitCommandException">A branch does not exist, or the remote refuses the push.</exception>
    public static async Task<bool> Submit(IPullRequestForge forge, StackGit stackGit, string trunk, IReadOnlyList<string> branches, (bool Force, Action<string> Say) mode, CancellationToken cancellationToken)
    {
        if (branches.Count == 0 || branches.Distinct(StringComparer.Ordinal).Count() != branches.Count || branches.Contains(trunk, StringComparer.Ordinal))
        {
            throw new ArgumentException($"Name each branch of the stack once, bottom first, without {trunk}.", nameof(branches));
        }

        var open = await forge.ListOpen(cancellationToken).ConfigureAwait(false);
        List<NewPullRequest> missing = [];
        for (var index = 0; index < branches.Count; index++)
        {
            var target = index == 0 ? trunk : branches[index - 1];
            if (open.FirstOrDefault(pull => !pull.FromFork && pull.Head == branches[index]) is { } existing)
            {
                mode.Say(string.Create(CultureInfo.InvariantCulture, $"{branches[index]}: #{existing.Number} is open onto {existing.Base}{(existing.Base == target ? string.Empty : $", but the stack expects {target}; change its base on the forge")}"));
                continue;
            }

            var (subject, body) = await stackGit.Describe(branches[index], cancellationToken).ConfigureAwait(false);
            missing.Add(new NewPullRequest(subject, body, branches[index], target));
            mode.Say($"{(mode.Force ? "opening" : "would open")} a pull request for {branches[index]} onto {target}: {subject}");
        }

        if (!mode.Force)
        {
            mode.Say("Preview only; nothing was pushed or opened. Pass --mode.Force to submit.");
            return true;
        }

        await stackGit.Push(branches, cancellationToken).ConfigureAwait(false);
        foreach (var pull in missing)
        {
            var number = await forge.Open(pull, cancellationToken).ConfigureAwait(false);
            mode.Say(string.Create(CultureInfo.InvariantCulture, $"{pull.Head}: opened #{number} onto {pull.Base}"));
        }

        return true;
    }
}
