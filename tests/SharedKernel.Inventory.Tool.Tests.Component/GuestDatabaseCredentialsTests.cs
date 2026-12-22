using System.Diagnostics;
using SharedKernel.Results;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Pins how the database credential is proven: an empty directory or an existing role that accepts only the approved password.</summary>
public sealed class GuestDatabaseCredentialsTests
{
    [Fact]
    public async Task The_standalone_database_is_targeted_with_its_role_database_and_declared_password()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();

        // Act
        var target = GuestDatabaseCredentials.From(database);

        // Assert
        target.Id.ShouldBe(database.Id);
        target.Root.ShouldBe(database.StorageRoot);
        target.Database.ShouldBe(database.DatabaseName);
        target.Role.ShouldBe("postgres");
        target.Password.ShouldBe(new(database.PasswordParameter, database.PasswordSecret));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_running_database_is_probed_first_with_a_random_control_and_then_with_the_approved_password_and_the_copy_is_wiped()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var sent = new List<(ProcessStartInfo Command, byte[] Input)>();
        var observer = ScriptedProcessRunner.Answering(_ => throw new InvalidOperationException("a running database is not observed"));
        var guest = new ServiceGuest(observer, (command, input, _) =>
        {
            sent.Add((command, input));
            return Task.FromResult(sent.Count == 1 ? Result.Error("control refused") : Result.Ok());
        });

        // Act
        var result = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string> { [database.Id] = "container-7" }, TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        sent.Count.ShouldBe(2);
        foreach (var (command, _) in sent)
        {
            command.FileName.ShouldBe("/usr/bin/docker");
            command.ArgumentList.Take(7).ShouldBe(["exec", "-i", "container-7", "/bin/sh", "-eu", "-c", command.ArgumentList[6]]);
            command.ArgumentList.Skip(7).ShouldBe(["credential-check", database.DatabaseName, database.Id, "postgres"]);
            command.ArgumentList[6].ShouldContain("psql -X -w", StringComparison.Ordinal);
        }

        sent[0].Input.Length.ShouldBe(64);
        System.Text.Encoding.ASCII.GetString(sent[0].Input).ShouldMatch("^[0-9A-F]{64}$");
        System.Text.Encoding.ASCII.GetString(sent[0].Input).ShouldNotBe(GuestDatabaseSamples.Approved);
        sent[1].Input.Any(static b => b != 0).ShouldBeFalse();
        sent[1].Input.Length.ShouldBe(GuestDatabaseSamples.Approved.Length);
    }

    [Fact]
    public async Task The_approved_password_reaches_the_probe_unchanged()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var seen = new List<string>();
        var guest = new ServiceGuest(ScriptedProcessRunner.Answering(_ => new(0, "")), (_, input, _) =>
        {
            seen.Add(System.Text.Encoding.ASCII.GetString(input));
            return Task.FromResult(seen.Count == 1 ? Result.Error("control refused") : Result.Ok());
        });
        var passwordBytes = new List<string>();
        var spy = new ServiceGuest(guest.Observer, async (command, input, token) =>
        {
            if (seen.Count == 1)
            {
                passwordBytes.Add(System.Text.Encoding.ASCII.GetString(input));
            }

            return await guest.Send(command, input, token);
        });

        // Act, Assert
        var checkedCredentials = await GuestDatabaseCredentials.Check(spy, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string> { [database.Id] = "c" }, TestContext.Current.CancellationToken);
        checkedCredentials.IsSuccess.ShouldBeTrue();

        passwordBytes.ShouldBe([GuestDatabaseSamples.Approved]);
    }

    [Fact]
    public async Task A_database_that_accepts_the_negative_control_is_refused_and_the_password_is_never_sent()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var sends = 0;
        var guest = new ServiceGuest(ScriptedProcessRunner.Answering(_ => new(0, "")), (_, _, _) =>
        {
            sends++;
            return Task.FromResult(Result.Ok());
        });

        // Act
        var result = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string> { [database.Id] = "c" }, TestContext.Current.CancellationToken);

        // Assert
        result.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldBe("The database accepted a negative authentication control. Its configured credential could not be verified.");
        sends.ShouldBe(1);
    }

    [Fact]
    public async Task A_database_that_refuses_the_approved_password_is_refused_and_the_copy_is_wiped()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        byte[] last = [];
        var guest = new ServiceGuest(ScriptedProcessRunner.Answering(_ => new(0, "")), (_, input, _) =>
        {
            last = input;
            return Task.FromResult(Result.Error("denied"));
        });

        // Act
        var result = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string> { [database.Id] = "c" }, TestContext.Current.CancellationToken);

        // Assert
        result.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldBe("The approved credential could not authenticate against the existing database.");
        last.Length.ShouldBe(GuestDatabaseSamples.Approved.Length);
        last.Any(static b => b != 0).ShouldBeFalse();
    }

    [Fact]
    public async Task A_database_that_is_not_running_must_have_an_empty_or_missing_directory()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var runs = new List<(string File, string[] Arguments)>();
        var observer = ScriptedProcessRunner.Answering(run =>
        {
            runs.Add((run.FileName, [.. run.Arguments]));
            return new(0, "");
        });
        var guest = new ServiceGuest(observer, (_, _, _) => throw new InvalidOperationException("nothing is sent to an uninitialized database"));

        // Act
        var result = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string>(), TestContext.Current.CancellationToken);

        // Assert
        result.IsSuccess.ShouldBeTrue();
        var run = runs.ShouldHaveSingleItem();
        run.File.ShouldBe("/bin/sh");
        run.Arguments.Take(2).ShouldBe(["-eu", "-c"]);
        run.Arguments[2].ShouldContain("find \"$1\" -mindepth 1 -maxdepth 1 -printf x -quit", StringComparison.Ordinal);
        run.Arguments.Skip(3).ShouldBe(["check-data", database.StorageRoot]);
    }

    [Theory]
    [InlineData(0, "x")]
    [InlineData(1, "")]
    [InlineData(1, "x")]
    public async Task A_directory_that_has_content_or_cannot_be_read_is_an_initialized_database_that_must_be_reachable(int exit, string output)
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var guest = new ServiceGuest(ScriptedProcessRunner.Answering(_ => new(exit, output)), (_, _, _) => throw new InvalidOperationException("nothing is sent"));

        // Act
        var result = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database)], new Dictionary<string, string>(), TestContext.Current.CancellationToken);

        // Assert
        result.TryGetError(out var error).ShouldBeTrue();
        error!.Detail.ShouldBe("An initialized database must be available to authenticate changed credentials before any mutation.");
    }

    [Fact]
    public async Task No_database_is_always_fine_and_the_first_failure_stops_the_walk()
    {
        // Arrange
        var database = GuestDatabaseSamples.Database();
        using var passwords = await GuestDatabaseSamples.Passwords(database);
        var sends = 0;
        var guest = new ServiceGuest(ScriptedProcessRunner.Answering(_ => new(0, "x")), (_, _, _) =>
        {
            sends++;
            return Task.FromResult(Result.Ok());
        });

        // Act, Assert
        var noDatabases = await GuestDatabaseCredentials.Check(guest, passwords, [], new Dictionary<string, string>(), TestContext.Current.CancellationToken);
        noDatabases.IsSuccess.ShouldBeTrue();
        var duplicateDatabases = await GuestDatabaseCredentials.Check(guest, passwords, [GuestDatabaseCredentials.From(database), GuestDatabaseCredentials.From(database)], new Dictionary<string, string>(), TestContext.Current.CancellationToken);
        duplicateDatabases.IsFailure.ShouldBeTrue();
        sends.ShouldBe(0);
    }
}
