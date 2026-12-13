using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace SharedKernel.Testing.AspNetCore.Tests.Component;

/// <summary>Tests that a host that refuses to start reports its own reason, whichever of the racing threads finishes first.</summary>
public sealed class StartupFailureTests
{
    private const string Reason = "refused at startup";
    private const int Hosts = 200;

    [Fact]
    public void Every_host_that_refuses_to_start_reports_its_own_reason()
    {
        // Arrange
        var failures = new ConcurrentBag<Exception>();

        // Act
        Parallel.For(0, Hosts, new ParallelOptions { MaxDegreeOfParallelism = 24 }, _ =>
        {
            using var factory = WebApplicationTestHost.Create<Program>(configureTestServices: static services =>
                services.AddOptions<ServiceProviderOptions>().Validate(static _ => false, Reason).ValidateOnStart());
            failures.Add(factory.StartupFailure());
        });

        // Assert
        failures.Count.ShouldBe(Hosts);
        failures.ShouldAllSatisfy(
            failure => failure.ShouldBeOfType<OptionsValidationException>().Message.ShouldBe(Reason),
            "the disposal of the host must not hide the reason");
    }

    [Fact]
    public void A_failure_before_the_host_exists_is_reported_as_thrown()
    {
        // Arrange
        using var factory = WebApplicationTestHost.Create<Program>(
            configureTestServices: static _ => throw new NotSupportedException(Reason));

        // Act
        var failure = factory.StartupFailure();

        // Assert
        failure.ShouldBeOfType<NotSupportedException>().Message.ShouldBe(Reason);
    }

    [Fact]
    public void A_host_that_starts_is_not_accepted_as_a_startup_failure()
    {
        // Arrange
        using var factory = WebApplicationTestHost.Create<Program>();
        Action act = () => factory.StartupFailure();

        // Act
        var failure = act.ShouldThrow<InvalidOperationException>();

        // Assert
        failure.Message.ShouldContain("expected to fail", StringComparison.Ordinal);
    }
}
