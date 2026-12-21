using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using Aspire.Hosting.Testing;
using SharedKernel.CodeAnalysis;
using SharedKernel.IntegrationTesting;

namespace SharedKernel.TestServices.Host;

/// <summary>
/// Owns the services that the test assemblies of a CI slice borrow, one of each: the PostgreSQL server, the Redis server, and
/// Umami with its test website on the PostgreSQL server (see <see cref="SharedTestServices"/>). The CI tool starts it with standard input redirected and
/// <see cref="ReadyFile.Variable"/> set, waits for the ready file, runs the tests with the values it holds, one per variable,
/// and then closes standard input. The host stops the services and exits 0 when standard input ends or fails or SIGTERM,
/// SIGINT or SIGHUP arrives; a second signal ends the process at once. A failure to start the PostgreSQL or Redis server exits 1 and
/// leaves no ready file; Umami that does not start is reported on standard error and handed over as unavailable. It never
/// prints a value it hands over, which can carry a password.
/// </summary>
internal static class Program
{
    // ponytail: Aspire's container runtime check does not observe the stop token, so a stop that arrives while it retries
    // (about a minute without a runtime) is honored only afterwards, and the host then exits 1, not 0; a second signal
    // ends the process at once. Aspire's own startup timeout cancels the start with no stop requested, so it reaches the
    // generic catch below as a cancellation; name the timeout there if that message ever hides a cause.
    [SuppressMessage(
        RuleCategories.Design,
        RuleIds.CA1031,
        Justification = "The host reports every failure on standard error and exits 1; an unhandled exception would only end the process without stopping the container first.")]
    private static async Task<int> Main(string[] args)
    {
        var runTests = args is ["--dotnet-test", ..];
        using var standardInput = runTests ? null : Console.OpenStandardInput();
        using var shutdown = new ShutdownRequest(standardInput, ShutdownRequest.TerminationSignals);
        try
        {
            if (runTests)
            {
                // WHY: the delegate runs before the first await of RunWithServices, so the builder is still created on the synchronous path.
                return await DotnetTest.RunWithServices(
                    args[1..],
                    async ct => await SharedTestServices.Start(CreateBuilder(), SharedTestServices.Variables, Console.Error, ct),
                    Console.Out,
                    shutdown.Token).ConfigureAwait(false);
            }

            var readyFile = ReadyFile.Resolve(Environment.GetEnvironmentVariable);
            await using var services = await SharedTestServices.Start(CreateBuilder(), args.Length == 0 ? SharedTestServices.Variables : args, Console.Error, shutdown.Token).ConfigureAwait(false);
            await Console.Out.WriteLineAsync(services.StartRecord).ConfigureAwait(false);
            ReadyFile.Publish(readyFile, services.Values);
            await Console.Out.WriteLineAsync("The test services are ready and the ready file holds the values.").ConfigureAwait(false);
            await shutdown.Wait().ConfigureAwait(false);
            await Console.Out.WriteLineAsync($"Stopping the test services: {shutdown.Reason}.").ConfigureAwait(false);
            return 0;
        }
        catch (OperationCanceledException) when (shutdown.Token.IsCancellationRequested)
        {
            await Console.Out.WriteLineAsync($"Stopping the test services: {shutdown.Reason}.").ConfigureAwait(false);
            return runTests ? 1 : 0;
        }
        catch (Exception failure)
        {
            await Console.Error.WriteLineAsync(failure.ToString()).ConfigureAwait(false);
            return 1;
        }
    }

    // Aspire locates generated DCP metadata by walking the synchronous builder-creation stack, so the builder is created
    // here, in an assembly that references Aspire.Hosting.AppHost, before the first await.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IDistributedApplicationTestingBuilder CreateBuilder() => AspireTestApplication.CreateBuilder();
}
