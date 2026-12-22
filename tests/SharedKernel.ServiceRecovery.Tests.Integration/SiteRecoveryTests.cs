using SharedKernel.Aspire.Hosting.Forgejo.Testing;
using SharedKernel.ServiceRecovery.Testing;

namespace SharedKernel.ServiceRecovery.Tests.Integration;

/// <summary>Exercises the production recovery command against two independently provisioned site deployments.</summary>
public sealed class SiteRecoveryTests
{
    [Fact]
    public async Task Fences_the_original_service_and_restores_its_private_repository_into_an_independent_cluster()
    {
        // Arrange
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromMinutes(20));
        var ct = timeout.Token;
        var borrowed = Environment.GetEnvironmentVariable(SiteRecoveryTrial.ConnectionVariable);
        await using var provisioned = borrowed is null ? new SiteRecoveryTrial() : null;

        // Act
        var handover = borrowed ?? await provisioned!.Prepare(ct);
        using var site = new SiteRecoveryCommands(handover);
        var sourceDeployment = await site.SourceDeployment(ct);
        var targetDeployment = await site.TargetDeployment(ct);
        var interruptedSource = site.SourceThatLosesItsStopAcknowledgement();
        Func<Task> attemptedBackup = async () => await interruptedSource.Backup(sourceDeployment, site.InterruptedArchive, site.Token, false, ct);
        await attemptedBackup.ShouldThrow<IOException>();
        var sourceBeforeBackup = await site.ReadSource(ct);
        sourceBeforeBackup.ShouldBeTheSeededRepository();
        var ordinaryBackup = await site.Invoke(["backup", .. site.Source, "--archive", site.OrdinaryArchive], ct);
        ordinaryBackup.ShouldExit(0);
        var sourceAfterBackup = await site.ReadSource(ct);
        sourceAfterBackup.ShouldBeTheSeededRepository();
        var restoreOfUnfencedArchive = await site.Invoke(["restore", .. site.Target, .. site.OriginalSource, "--archive", site.OrdinaryArchive, "--identity", site.IdentityFile], ct);
        restoreOfUnfencedArchive.ShouldExit(1);
        var fence = await site.Invoke(["fence", .. site.Source, "--archive", site.FencedArchive], ct);
        fence.ShouldExit(0);
        var repeatedFence = await site.Invoke(["fence", .. site.Source, "--archive", site.FencedArchive], ct);
        repeatedFence.ShouldExit(0);
        string[] restore = ["restore", .. site.Target, .. site.OriginalSource, "--archive", site.FencedArchive, "--identity", site.IdentityFile];
        await using var runtime = new ForgejoRuntime();
        await site.QueryTarget(runtime, "CREATE TABLE preservation_check (value integer); INSERT INTO preservation_check VALUES (17)", ct);
        var refusedRestore = await site.Invoke(restore, ct);
        refusedRestore.ShouldExit(1);
        var retained = await site.QueryTarget(runtime, "SELECT value FROM preservation_check", ct);
        retained.Trim().ShouldBe("17");
        await site.QueryTarget(runtime, "DROP TABLE preservation_check", ct);
        var interruptedTarget = site.TargetThatLosesItsStartAcknowledgement();
        Func<Task> attemptedRestore = async () => await interruptedTarget.Restore(sourceDeployment, targetDeployment, site.FencedArchive, site.Identity, site.Token, ct);
        await attemptedRestore.ShouldThrow<IOException>();
        var restoredObjects = await site.QueryTarget(runtime, "SELECT count(*) FROM pg_tables WHERE schemaname='public'", ct);
        restoredObjects.Trim().ShouldBe("0");
        var stopped = await site.TargetServiceRunning(runtime, ct);
        stopped.Trim().ShouldBe("false");
        var firstRestore = await site.Invoke(restore, ct);
        firstRestore.ShouldExit(0);
        var verification = await site.Invoke(["verify", .. site.Target, "--archive", site.FencedArchive, "--identity", site.IdentityFile], ct);
        verification.ShouldExit(0);
        var secondRestore = await site.Invoke(restore, ct);
        secondRestore.ShouldExit(0);
        var targetAfterRestore = await site.ReadTarget(ct);
        targetAfterRestore.ShouldBeTheSeededRepository();
    }
}
