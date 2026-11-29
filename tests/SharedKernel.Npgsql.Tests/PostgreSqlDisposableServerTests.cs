using SharedKernel.IntegrationTesting;

namespace SharedKernel.Npgsql.Tests;

/// <summary>Tests the arguments that run a disposable PostgreSQL test server without durability.</summary>
public sealed class PostgreSqlDisposableServerTests
{
    [Fact]
    public void The_non_durable_arguments_turn_off_fsync_synchronous_commit_and_full_page_writes()
    {
        // Arrange
        var arguments = PostgreSqlDisposableServer.NonDurableArguments;

        // Act
        var settings = arguments.Where((_, index) => index % 2 == 1).ToArray();
        var switches = arguments.Where((_, index) => index % 2 == 0).Distinct(StringComparer.Ordinal).ToArray();

        // Assert
        switches.ShouldBe(["-c"]);
        settings.ShouldBe(["fsync=off", "synchronous_commit=off", "full_page_writes=off"]);
    }

    [Fact]
    public async Task A_server_without_durability_passes_the_non_durable_arguments_to_postgres()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        await using var builder = AspireTestApplication.CreateBuilder();
        var server = builder.AddPostgres("disposable-postgres");

        // Act
        _ = server.WithoutDurability();
        List<object> arguments = [];
        foreach (var annotation in server.Resource.Annotations.OfType<CommandLineArgsCallbackAnnotation>())
        {
            await annotation.Callback(new CommandLineArgsCallbackContext(arguments, server.Resource, ct));
        }

        // Assert
        arguments.Cast<string>().ToArray().ShouldBe([.. PostgreSqlDisposableServer.NonDurableArguments]);
    }
}
