using SharedKernel.Testing;

namespace SharedKernel.Sandbox.Containers.Tests.Unit;

/// <summary>Checks how the files of a command and the free space of the disks are watched.</summary>
public sealed class DiskWatchTests
{
    private const long Floor = 1000;
    private static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(10);

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsLinux), Skip = PlatformProbes.NotLinuxReason)]
    public void Every_file_counts_and_links_do_not()
    {
        // Arrange
        using var disks = new Disks();
        Disks.Write(Path.Join(disks.Workspace, "a"), 100);
        Disks.Write(Path.Join(Directory.CreateDirectory(Path.Join(disks.Workspace, "sub")).FullName, "b"), 50);
        Disks.Write(Path.Join(disks.Home, ".hidden"), 25);
        Disks.Write(Path.Join(disks.Outside, "large"), 5000);
        File.CreateSymbolicLink(Path.Join(disks.Workspace, "file-link"), Path.Join(disks.Outside, "large"));
        Directory.CreateSymbolicLink(Path.Join(disks.Workspace, "directory-link"), disks.Outside);

        // Act
        var used = disks.Watch(new SandboxLimits()).UsedBytes();

        // Assert
        used.ShouldBe(175);
    }

    [Fact(SkipType = typeof(PlatformProbes), SkipUnless = nameof(PlatformProbes.IsUnprivilegedUnix), Skip = PlatformProbes.PermissionsNotBindingReason)]
    public void A_directory_that_cannot_be_read_does_not_count()
    {
        // Arrange
        using var disks = new Disks();
        Disks.Write(Path.Join(disks.Workspace, "a"), 100);
        disks.Lock("locked", 5000);

        // Act
        var used = disks.Watch(new SandboxLimits()).UsedBytes();

        // Assert
        used.ShouldBe(100);
    }

    [Theory]
    [InlineData(175, false)]
    [InlineData(174, true)]
    public void Files_beyond_the_limit_reach_it(long disk, bool reached)
    {
        // Arrange
        using var disks = new Disks();
        Disks.Write(Path.Join(disks.Workspace, "a"), 100);
        Disks.Write(Path.Join(disks.Home, "b"), 75);

        // Act
        var exceeded = disks.Watch(new SandboxLimits { Disk = disk }).IsExceeded();

        // Assert
        exceeded.ShouldBe(reached);
    }

    [Theory]
    [InlineData(Floor, false)]
    [InlineData(Floor - 1, true)]
    public void Too_little_free_space_on_any_disk_reaches_the_limit(long free, bool reached)
    {
        // Arrange
        using var disks = new Disks();
        var watch = disks.Watch(new SandboxLimits { FreeDisk = Floor }, path => path == Disks.Storage ? free : long.MaxValue);

        // Act
        var exceeded = watch.IsExceeded();

        // Assert
        exceeded.ShouldBe(reached);
    }

    [Fact]
    public void A_command_does_not_start_when_too_little_space_is_free()
    {
        // Arrange
        using var disks = new Disks();
        var watch = disks.Watch(new SandboxLimits { FreeDisk = Floor }, static path => path == Disks.Storage ? Floor - 1 : long.MaxValue);

        // Act
        var start = watch.CheckStart;

        // Assert
        start.ShouldThrow<InvalidOperationException>().Message.ShouldContain(Disks.Storage, StringComparison.Ordinal);
    }

    [Fact]
    public void A_command_starts_when_exactly_the_space_it_needs_is_free()
    {
        // Arrange
        using var disks = new Disks();
        var watch = disks.Watch(new SandboxLimits { FreeDisk = Floor }, static _ => Floor);

        // Act
        var problem = Record.Exception(watch.CheckStart);

        // Assert
        problem.ShouldBeNull();
    }

    [Fact]
    public async Task The_watch_stops_the_command_once_the_limit_is_reached()
    {
        // Arrange
        using var disks = new Disks();
        int checks = 0;
        var watch = disks.Watch(new SandboxLimits { FreeDisk = Floor }, _ => Interlocked.Increment(ref checks) > 9 ? 0 : long.MaxValue);
        using var stop = new CancellationTokenSource();

        // Act
        await watch.Watch(Interval, stop);

        // Assert
        (watch.IsReached, stop.IsCancellationRequested).ShouldBe((true, true));
    }

    [Fact]
    public async Task The_watch_ends_without_a_result_when_the_command_ends()
    {
        // Arrange
        using var disks = new Disks();
        var watch = disks.Watch(new SandboxLimits());
        using var stop = new CancellationTokenSource();

        // Act
        await Task.WhenAll(watch.Watch(Interval, stop), stop.CancelAsync());

        // Assert
        watch.IsReached.ShouldBeFalse();
    }
}
