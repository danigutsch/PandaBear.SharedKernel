namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Records every secret buffer that the tool overwrites while it is alive, with its length and whether it was zeroed.</summary>
internal sealed class VaultwardenWipeLog : IDisposable
{
    private readonly IDisposable watch;

    private VaultwardenWipeLog()
    {
        watch = VaultwardenWipe.Watch(buffer => Wipes.Add((buffer.Length, buffer.All(static b => b == 0))));
    }

    /// <summary>Gets the length of each overwritten buffer and whether it was zero when the tool released it, in order.</summary>
    public List<(int Length, bool Zero)> Wipes { get; } = [];

    /// <summary>Starts recording overwritten buffers.</summary>
    public static VaultwardenWipeLog Start() => new();

    /// <summary>Forgets what was recorded so far.</summary>
    public void Clear() => Wipes.Clear();

    /// <summary>Verifies that exactly these buffers were overwritten, in order.</summary>
    /// <param name="expected">The length and zero state of each buffer.</param>
    public void ShouldHaveOverwritten(params (int Length, bool Zero)[] expected) => Wipes.ToArray().ShouldBe(expected);

    /// <summary>Verifies that every overwritten buffer was zero.</summary>
    public void ShouldHaveOnlyZeroedBuffers() => Wipes.Any(static item => !item.Zero).ShouldBeFalse();

    /// <summary>Verifies the overwritten buffers by length, calling every RSA key a big one, as <c>17x1,18x1,64x4,bigx1</c>.</summary>
    /// <param name="expected">The expected summary.</param>
    /// <param name="message">Context shown when the summary differs, or <see langword="null"/>.</param>
    public void ShouldSummarize(string expected, string? message = null)
    {
        if (message is null)
        {
            VaultwardenSites.Summary(Wipes).ShouldBe(expected);
            return;
        }

        VaultwardenSites.Summary(Wipes).ShouldBe(expected, message);
    }

    /// <inheritdoc />
    public void Dispose() => watch.Dispose();
}
