using System.Runtime.Versioning;
using System.Text;
using SharedKernel.IO;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Writes the global configuration of a <see cref="GitScenario"/> without the kinds that make its content.</summary>
[UnsupportedOSPlatform("windows")]
internal static class GitWriteScenario
{
    /// <summary>Returns the path of the lock of Git.</summary>
    public static string LockOf(GitScenario git) => git.Home.PathOf(GitScenario.Config + ".lock");

    /// <summary>Returns the path of the only open exchange.</summary>
    public static string Pending(GitScenario git) =>
        Path.Join(git.RecoveryPath, git.Retained.Where(static name => name.StartsWith("pending.", StringComparison.Ordinal)).ShouldHaveSingleItem());

    /// <summary>Returns the content of a file of the recovery directory.</summary>
    public static string Content(GitScenario git, string retained) => File.ReadAllText(Path.Join(git.RecoveryPath, retained));

    /// <summary>Returns what a write would do, or why it is refused.</summary>
    public static async Task<string> Plan(GitScenario git, string content, bool usesJournal)
    {
        var observation = await StepRun.Plan(Step(git, content, usesJournal, AtomicExchange.TryExchange, GitDeclaration.DefaultKeptVersions));
        return observation.Reason ?? observation.Descriptions().ShouldHaveSingleItem();
    }

    /// <summary>Writes the configuration and returns why that failed, or <see langword="null"/>.</summary>
    /// <param name="git">The home directory.</param>
    /// <param name="content">The new configuration.</param>
    /// <param name="usesJournal">Whether the files are exchanged through the journal.</param>
    /// <param name="interfere">What another program does after the observation.</param>
    /// <param name="exchange">What exchanges the files.</param>
    /// <param name="keptVersions">How many versions stay.</param>
    public static async Task<string?> Write(
        GitScenario git,
        string content,
        bool usesJournal,
        Action? interfere = null,
        Func<string, string, bool>? exchange = null,
        int keptVersions = GitDeclaration.DefaultKeptVersions)
    {
        var step = Step(git, content, usesJournal, exchange ?? AtomicExchange.TryExchange, keptVersions);
        var report = await StepRun.Apply(new InterferingStep(step, interfere ?? (static () => { })));
        return report.Failure() ?? report.Steps[0].Observed.Reason;
    }

    /// <summary>Stops a write right before or right after the exchange, as a crash would, with the lock still taken.</summary>
    public static async Task Interrupt(GitScenario git, string content, bool isExchanged)
    {
        var claim = string.Empty;
        _ = await Write(git, content, usesJournal: true, exchange: (staged, active) =>
        {
            claim = git.Retained.Single(static name => name.StartsWith("claim.", StringComparison.Ordinal));
            if (isExchanged)
            {
                AtomicExchange.TryExchange(staged, active).ShouldBeTrue();
            }

            throw new IOException("stopped");
        });
        var path = Path.Join(git.RecoveryPath, claim);
        await File.WriteAllTextAsync(path, claim["claim.".Length..], TestContext.Current.CancellationToken);
        File.CreateHardLink(LockOf(git), path);
    }

    private static OneChangeStep Step(GitScenario git, string content, bool usesJournal, Func<string, string, bool> exchange, int keptVersions) => new(async token =>
    {
        HomeDescent descent = new(git.Home.Home, RepositoryPath.Parse(GitScenario.Config), AllowsGroupWrite: true);
        GitWrite write = new(descent, GitScenario.Recovery) { UsesJournal = usesJournal, Exchange = exchange, KeptVersions = keptVersions };
        return await write.Plan(await HomeWrite.Observe(descent, token), Encoding.UTF8.GetBytes(content), token);
    });
}
