using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Checks the state of a <see cref="SigningRepository"/>.</summary>
internal static class SigningRepositoryShouldExtensions
{
    /// <summary>Checks that a refused run left the local branch, the remote branch and the recovery references alone.</summary>
    public static async Task ShouldHaveUnchangedTopic(this SigningRepository repository)
    {
        var head = await repository.Id("HEAD");
        var tip = await repository.OriginTip();
        tip.ShouldBe(head, "The remote branch keeps its commits.");
        var subject = await repository.Git("log", "-1", "--format=%s");
        subject.ShouldBe("fix: second topic change", "The local branch keeps its commits.");
        await repository.ShouldHaveNoRecoveryReference();
    }

    /// <summary>Checks that a run was refused because something differs from what the preview showed.</summary>
    public static void ShouldNeedAnotherReview(this CommandRun run)
    {
        run.ShouldFail(ToolExitCodes.NoResult, "Run the preview again and review it");
        var others = run.Output.Split('\n').Where(static line => line.Length > 0 && !line.StartsWith("push address: ", StringComparison.Ordinal)
            && !line.StartsWith("base address: ", StringComparison.Ordinal));
        others.ShouldBeEmpty("Only the addresses are named, and nothing is proposed that could pass for the reviewed preview.");
    }

    /// <summary>Checks that a refused run signed and moved nothing.</summary>
    public static async Task ShouldStillBeAt(this SigningRepository repository, string commit)
    {
        var head = await repository.Id("HEAD");
        head.ShouldBe(commit, "The local branch keeps its commits.");
        await repository.ShouldHaveNoRecoveryReference();
    }

    /// <summary>Checks that no signed commit waits for its publication.</summary>
    public static async Task ShouldHaveNoRecoveryReference(this SigningRepository repository)
    {
        var references = await repository.Git("for-each-ref", SigningRepository.SigningRefs);
        references.ShouldBe(string.Empty, "No recovery reference is left.");
    }
}
