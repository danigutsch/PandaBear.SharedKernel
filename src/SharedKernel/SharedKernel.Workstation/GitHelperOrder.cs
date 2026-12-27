using System.Globalization;

namespace SharedKernel.Workstation;

/// <summary>
/// Decides where the managed credential helper stands, so that Git still asks the helpers of the user first wherever they apply. It reports
/// every address at which Git would ask no helper, or the managed one before one of the user.
/// </summary>
/// <param name="git">Reads the settings, and tells which of them Git applies to an address.</param>
/// <param name="credential">The managed helper.</param>
/// <param name="managed">The installed files of every managed helper, below the home directory. Their settings are not those of the user.</param>
/// <param name="note">Receives what the user should know. A note never has the value of a helper, which can be a command with a secret.</param>
internal sealed class GitHelperOrder(GitProgram git, GitCredentialDeclaration credential, IReadOnlyList<string> managed, Action<string> note)
{
    private const string Probe = "sharedkernel-probe-";

    /// <summary>Returns the place of the include that clears earlier helpers.</summary>
    /// <param name="global">The global configuration.</param>
    /// <param name="cancellationToken">Cancels the questions to Git.</param>
    /// <exception cref="InvalidOperationException">Git is too old, cannot read a file, or refuses a setting.</exception>
    public async Task<GitHelperPlacement> Decide(string global, CancellationToken cancellationToken)
    {
        await git.RequireGivenConfiguration(cancellationToken).ConfigureAwait(false);
        var settings = await Settings(global, cancellationToken).ConfigureAwait(false);
        foreach (var setting in settings.Where(static setting => setting is { IsHelper: true, Value: null }))
        {
            note($"{setting.File} has the key {setting.ShownKey} without a value, which Git refuses. Give the key a value or remove it.");
        }

        // WHY: A key can have a password, so the question has a pattern for all of them and never a key as an argument.
        foreach (var file in settings.Where(static setting => setting is { IsHelper: false, IsConditional: false }).Select(static setting => setting.File).Distinct())
        {
            if (await git.Refusal(file, ["--type=bool", "--get-regexp", GitSetting.PathRuleKeys], cancellationToken).ConfigureAwait(false) is { } reason)
            {
                throw new InvalidOperationException($"Git refuses a credential setting of {file}: {reason}");
            }
        }

        var requests = await Requests(settings, cancellationToken).ConfigureAwait(false);
        var conditional = await Conditional(settings, cancellationToken).ConfigureAwait(false);
        var placement = Asked(requests[0].Applied, GitHelperPlacement.None).Helpers.Count != 0 ? GitHelperPlacement.None
            : settings.Any(static setting => setting is { IsLocal: false, NamesHelper: true }) || conditional.Any(static include => !include.IsLocal) ? GitHelperPlacement.BeforeUser
            : GitHelperPlacement.AfterUser;
        Report(requests, conditional, placement, global);
        return placement;
    }

    private async Task<List<GitSetting>> Settings(string global, CancellationToken cancellationToken)
    {
        string[] origins = [.. managed.Select(Origin)];
        List<GitSetting> settings = [];
        foreach (var file in (string[])[global, Path.Join(git.Home, ".gitconfig")])
        {
            if (!File.Exists(file))
            {
                continue;
            }

            var fields = await git.Ask(file, default, ["--includes", "--show-origin", "--get-regexp", GitSetting.Keys], cancellationToken).ConfigureAwait(false)
                ?? throw Unreadable(file);
            settings.AddRange(fields.Chunk(2)
                .Where(pair => pair.Length == 2 && !origins.Contains(pair[0]))
                .Select(pair => (Origin: pair[0]["file:".Length..], Entry: pair[1].Split('\n', 2)))
                .Select(pair => new GitSetting(file != global, pair.Origin, pair.Entry[0], pair.Entry is [_, var value] ? value : null)));
        }

        return settings;
    }

    private string Origin(string file) => "file:" + Path.Join(git.Home, file);

    /// <summary>Asks Git which helpers apply to the managed address, and to each address below it that a helper of the user is limited to.</summary>
    private async Task<List<(string Address, List<GitSetting> Applied)>> Requests(List<GitSetting> settings, CancellationToken cancellationToken)
    {
        var probed = settings.Where(static setting => !setting.IsConditional && (!setting.IsHelper || setting.Value is not null)).ToArray();
        string[] addresses =
        [
            .. settings.Where(static setting => setting.IsHelper && setting.Scope.Length != 0).Select(setting => Below(setting.Scope)).Prepend(credential.Address).Distinct(),
        ];
        var answers = new List<GitSetting>?[addresses.Length];
        await Parallel.ForEachAsync(Enumerable.Range(0, addresses.Length), cancellationToken, async (index, stop) =>
            answers[index] = await Applied(addresses[index], probed, stop).ConfigureAwait(false)).ConfigureAwait(false);
        if (answers[0] is null)
        {
            throw new InvalidOperationException($"Git does not apply the managed credential helper to {credential.Address}.");
        }

        return [.. addresses.Zip(answers).Where(static pair => pair.Second is not null).Select(static pair => (pair.First, pair.Second!))];
    }

    /// <summary>
    /// Returns the settings that Git applies to an address, in the order in which it reads them. A command that only prints its position takes
    /// the place of each helper, so no program of the user runs.
    /// </summary>
    /// <returns>The settings, or <see langword="null"/> when the managed helper does not apply to the address.</returns>
    private async Task<List<GitSetting>?> Applied(string address, GitSetting[] probed, CancellationToken cancellationToken)
    {
        (string, string)[] probes =
        [
            .. probed.Select(static (setting, index) => (
                setting.Key,
                setting.IsHelper ? string.Create(CultureInfo.InvariantCulture, $"!echo {Probe}{index} >&2;:") : setting.Value ?? "true")),
            (credential.Key, $"!echo {Probe}managed >&2;:"),
            ("credential.helper", "!echo username=probe; echo password=probe;:"),
        ];
        var (isAnswered, error) = await git.Fill(address, probes, cancellationToken).ConfigureAwait(false);
        if (!isAnswered && GitProgram.Reason(error) is { } reason)
        {
            var files = string.Join(" and ", probed.Select(static setting => setting.File).Distinct());
            throw new InvalidOperationException($"Git cannot choose a credential helper for {GitSetting.Shown(address)} from the settings of {files}: {reason}");
        }

        var marks = error.Split('\n').Where(static line => line.StartsWith(Probe, StringComparison.Ordinal)).Select(static line => line[Probe.Length..]).ToArray();
        return isAnswered && marks.Contains("managed")
            ? [.. marks.Where(static mark => mark != "managed").Select(mark => probed[int.Parse(mark, CultureInfo.InvariantCulture)])]
            : null;
    }

    /// <summary>Returns the address below the managed host that a scope could mean: its user and its path. Git then decides whether the scope applies.</summary>
    private string Below(string scope)
    {
        var rest = scope.IndexOf("://", StringComparison.Ordinal) is >= 0 and var scheme ? scope[(scheme + 3)..] : scope;
        var slash = rest.IndexOf('/', StringComparison.Ordinal);
        var authority = slash < 0 ? rest : rest[..slash];
        var user = authority[..(authority.LastIndexOf('@', StringComparison.Ordinal) + 1)];
        return $"https://{user}{credential.Address["https://".Length..]}{(slash < 0 ? string.Empty : rest[slash..])}";
    }

    /// <summary>Returns the conditional includes whose file names or clears a helper.</summary>
    private async Task<List<GitSetting>> Conditional(List<GitSetting> settings, CancellationToken cancellationToken)
    {
        List<GitSetting> found = [];
        foreach (var include in settings.Where(static setting => setting is { IsConditional: true, Value: not null }))
        {
            var target = include.Value!.StartsWith("~/", StringComparison.Ordinal)
                ? Path.Join(git.Home, include.Value[2..])
                : Path.GetFullPath(include.Value, Path.GetDirectoryName(include.File)!);
            if (!File.Exists(target))
            {
                continue;
            }

            var helpers = await git.Ask(target, default, ["--includes", "--get-regexp", GitSetting.HelperKeys], cancellationToken).ConfigureAwait(false)
                ?? throw Unreadable(target);
            if (helpers.Length != 0)
            {
                found.Add(include);
            }
        }

        return found;
    }

    /// <summary>
    /// Returns the helpers that Git asks, in order, where <see langword="null"/> is the managed one. An empty helper clears the ones before it.
    /// </summary>
    private static (List<GitSetting?> Helpers, GitSetting? Cleared) Asked(List<GitSetting> applied, GitHelperPlacement placement)
    {
        List<GitSetting?> helpers = [];
        GitSetting? cleared = null;
        Read(isLocal: false);
        if (placement == GitHelperPlacement.AfterUser)
        {
            helpers.Clear();
        }

        if (placement != GitHelperPlacement.None)
        {
            helpers.Add(null);
        }

        Read(isLocal: true);
        return (helpers, cleared);

        void Read(bool isLocal)
        {
            foreach (var setting in applied.Where(setting => setting.IsLocal == isLocal && setting.IsHelper))
            {
                if (setting.Clears)
                {
                    cleared = setting;
                    helpers.Clear();
                }
                else
                {
                    helpers.Add(setting);
                }
            }
        }
    }

    private void Report(List<(string Address, List<GitSetting> Applied)> requests, List<GitSetting> conditional, GitHelperPlacement placement, string global)
    {
        if (placement == GitHelperPlacement.None)
        {
            foreach (var setting in Asked(requests[0].Applied, placement).Helpers.OfType<GitSetting>())
            {
                note($"{setting.File} already names a credential helper for {credential.Address} with {setting.ShownKey}. It stays in use, and Git never asks the managed one. Remove that setting to use the managed one.");
            }
        }

        foreach (var (address, applied) in requests)
        {
            var (helpers, cleared) = Asked(applied, placement);
            if (helpers.Count == 0 && cleared is not null)
            {
                note($"{cleared.File} clears the credential helpers for {GitSetting.Shown(address)} with an empty {cleared.ShownKey}, so Git asks none there. Remove that line, or add a helper after it.");
            }
            else if (helpers is [null, ..])
            {
                foreach (var shadowed in helpers.OfType<GitSetting>())
                {
                    note($"{shadowed.File} names the credential helper {shadowed.ShownKey}, which Git reads after the managed one, so for {GitSetting.Shown(address)} it asks the managed one first. Move that setting to {global} to have it asked first.");
                }
            }
        }

        if (placement != GitHelperPlacement.None)
        {
            foreach (var include in conditional.Where(static include => include.IsLocal))
            {
                note($"{include.File} includes a file with credential helpers for some repositories ({include.ShownKey}), which Git reads after the managed helper. Move that include to {global} to have its helpers asked first.");
            }
        }
    }

    private static InvalidOperationException Unreadable(string file) => new($"Git cannot read {file}. Correct it first.");
}
