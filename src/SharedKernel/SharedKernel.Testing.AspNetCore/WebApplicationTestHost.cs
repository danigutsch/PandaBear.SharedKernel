using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Console;
using Xunit;

namespace SharedKernel.Testing.AspNetCore;

/// <summary>
/// Creates ASP.NET Core test hosts with consistent bad-request responses and optional environment and service overrides. The hosts do not
/// watch configuration files (<c>hostBuilder:reloadConfigOnChange=false</c>), so parallel test hosts do not exhaust the per-user
/// file-watcher (inotify) limit. They log to the output of the test that creates them (<see cref="TestOutputLoggerProvider"/>) instead of
/// the console: the runner shows a test's output only when the test fails, while <c>dotnet test</c> streams what the test process writes
/// to its console for every test.
/// </summary>
public static class WebApplicationTestHost
{
    private const string ReloadConfigOnChangeKey = "hostBuilder:reloadConfigOnChange";

    /// <summary>
    /// Creates a web application factory for the target application assembly.
    /// </summary>
    public static WebApplicationFactory<TEntryPoint> Create<TEntryPoint>(
        string? environment = null,
        Action<IServiceCollection>? configureTestServices = null,
        Action<HttpClient>? configureClient = null,
        IReadOnlyDictionary<string, string?>? configuration = null)
        where TEntryPoint : class
    {
        return new ConfigurableWebApplicationFactory<TEntryPoint>(
            environment,
            configureTestServices,
            configureClient,
            configuration,
            TestContext.Current.TestOutputHelper);
    }

    /// <summary>Starts the host of <paramref name="factory"/>, which must fail, and returns the reason the host itself gives.</summary>
    /// <param name="factory">The factory whose application is expected to refuse to start. The caller keeps its ownership.</param>
    /// <returns>The exception the host logged, or the one that stopped the application before it had a host.</returns>
    /// <remarks>
    /// Do not assert on what <see cref="WebApplicationFactory{TEntryPoint}.CreateClient()"/> throws: it races with the application, which
    /// disposes its host when startup fails, and sometimes reports <see cref="ObjectDisposedException"/> instead of the reason.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="factory"/> is null.</exception>
    /// <exception cref="InvalidOperationException">The host started.</exception>
    public static Exception StartupFailure<TEntryPoint>(this WebApplicationFactory<TEntryPoint> factory)
        where TEntryPoint : class
    {
        ArgumentNullException.ThrowIfNull(factory);

        using var recorder = new StartupFailureRecorder();
        using var recorded = factory.WithWebHostBuilder(builder =>
            Microsoft.AspNetCore.TestHost.WebHostBuilderExtensions.ConfigureTestServices(builder, services => services.AddLogging(logging =>
                logging.AddProvider(recorder).AddFilter<StartupFailureRecorder>(null, LogLevel.Trace))));
        var thrown = Record.Exception(() => recorded.CreateClient().Dispose())
            ?? throw new InvalidOperationException("The host started, but its startup was expected to fail.");
        return recorder.Failure ?? thrown;
    }

    private static void LogToTestOutput(IServiceCollection services, ITestOutputHelper? owner)
    {
        foreach (var console in services.Where(static service =>
                     service.ServiceType == typeof(ILoggerProvider) && service.ImplementationType == typeof(ConsoleLoggerProvider)).ToArray())
        {
            services.Remove(console);
        }

        services.AddSingleton<ILoggerProvider>(new TestOutputLoggerProvider(owner));
    }

    private sealed class ConfigurableWebApplicationFactory<TEntryPoint>(
        string? environment,
        Action<IServiceCollection>? configureTestServices,
        Action<HttpClient>? configureClient,
        IReadOnlyDictionary<string, string?>? configuration,
        ITestOutputHelper? owner)
        : WebApplicationFactory<TEntryPoint>
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            // WORKAROUND: tests never reload configuration, and one appsettings watcher per file and host exhausts the per-user inotify limit when
            // many test hosts run in parallel. The caller's configuration below can still turn reloading back on.
            builder.UseSetting(ReloadConfigOnChangeKey, "false");

            if (environment is not null)
            {
                HostingAbstractionsWebHostBuilderExtensions.UseEnvironment(
                    builder,
                    environment);
            }

            if (configuration is not null)
            {
                foreach (var (key, value) in configuration)
                {
                    builder.UseSetting(key, value);
                }

                builder.ConfigureAppConfiguration((_, configurationBuilder) => configurationBuilder.AddInMemoryCollection(configuration));
            }

            Microsoft.AspNetCore.TestHost.WebHostBuilderExtensions.ConfigureTestServices(builder, services =>
            {
                services.AddTestRequestBindingDefaults();
                LogToTestOutput(services, owner);
                configureTestServices?.Invoke(services);
            });
        }

        protected override void ConfigureClient(HttpClient client)
        {
            base.ConfigureClient(client);
            configureClient?.Invoke(client);
        }
    }
}
