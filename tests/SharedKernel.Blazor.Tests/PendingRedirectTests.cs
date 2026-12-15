using SharedKernel.Testing;

namespace SharedKernel.Blazor.Tests;

/// <summary>Tests the redirect that an edit page announces after a save.</summary>
[Trait(TestTraitNames.ScopeName, "unit")]
public sealed class PendingRedirectTests
{
    private static readonly TimeSpan Delay = TimeSpan.FromSeconds(3);

    [Fact]
    public async Task The_page_may_redirect_when_the_delay_ends()
    {
        // Arrange
        var time = new ManualTimeProvider();
        await using var redirect = new PendingRedirect(Delay);

        // Act
        var wait = redirect.Wait(time);
        redirect.IsPending.ShouldBeTrue();
        time.Advance(Delay);
        var mayRedirect = await wait;

        // Assert
        mayRedirect.ShouldBeTrue();
        redirect.IsPending.ShouldBeTrue();
        redirect.IsCancelled.ShouldBeFalse();
    }

    [Fact]
    public async Task Staying_cancels_the_wait_and_the_page_does_not_redirect()
    {
        // Arrange
        var time = new ManualTimeProvider();
        await using var redirect = new PendingRedirect(Delay);
        var wait = redirect.Wait(time);

        // Act
        await redirect.Cancel();
        var mayRedirect = await wait;

        // Assert
        mayRedirect.ShouldBeFalse();
        redirect.IsCancelled.ShouldBeTrue();
        redirect.IsPending.ShouldBeFalse();
    }

    [Fact]
    public async Task Reset_forgets_that_the_user_stayed()
    {
        // Arrange
        var time = new ManualTimeProvider();
        await using var redirect = new PendingRedirect(Delay);
        var wait = redirect.Wait(time);
        await redirect.Cancel();
        await wait;

        // Act
        redirect.Reset();

        // Assert
        redirect.IsCancelled.ShouldBeFalse();
        redirect.IsPending.ShouldBeFalse();
    }

    [Fact]
    public async Task Closing_the_page_ends_the_wait_and_a_later_wait_does_not_redirect()
    {
        // Arrange
        var time = new ManualTimeProvider();
        var redirect = new PendingRedirect(Delay);
        var wait = redirect.Wait(time);

        // Act
        await redirect.DisposeAsync();
        var first = await wait;
        var later = await redirect.Wait(time);

        // Assert
        first.ShouldBeFalse();
        later.ShouldBeFalse();
    }

    [Fact]
    public async Task The_delay_must_be_positive_and_the_clock_given()
    {
        // Arrange & Act
        var noDelay = () => new PendingRedirect(TimeSpan.Zero);
        var noClock = async () => await new PendingRedirect(Delay).Wait(null!);

        // Assert
        noDelay.ShouldThrow<ArgumentOutOfRangeException>();
        await noClock.ShouldThrow<ArgumentNullException>();
    }
}
