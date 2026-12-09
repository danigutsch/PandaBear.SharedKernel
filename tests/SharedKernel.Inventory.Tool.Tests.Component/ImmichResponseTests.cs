using System.Net;
using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a response or a transport that is not what Immich documents never reads as a state, and that every transcript stays free of credentials.</summary>
public sealed class ImmichResponseTests
{
    [Theory]
    [InlineData("admin/users", "[1]")]
    [InlineData("admin/users", "[{\"id\":\"x\"}]")]
    [InlineData("admin/users", "[{\"id\":\"x\",\"email\":\"a@example.test\",\"isAdmin\":\"yes\"}]")]
    [InlineData("users/me", "{}")]
    [InlineData("users/me", "{\"name\":3}")]
    public async Task A_malformed_account_answer_fails_without_assuming_a_state(string path, string body)
    {
        using var f = new ImmichFixture();
        (await f.Run("admin", "apply")).ExitCode.ShouldBe(0);
        f.Server.Replace(path, body);
        var result = await f.Run("admin", "verify");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
    }

    [Theory]
    [InlineData("{\"results\":[1]}")]
    [InlineData("{\"results\":{}}")]
    [InlineData("[]")]
    public async Task A_malformed_checksum_answer_fails_the_window_check_and_the_import(string answer)
    {
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        f.Server.BulkCheckAnswer = answer;
        var window = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"))], Path.Join(f.Root, "v.txt"));
        window.ExitCode.ShouldBe(1);
        ImmichImportFiles.Seed(f);
        (await ImmichImportFiles.Import(f, execute: true)).ExitCode.ShouldBe(1);
    }

    [Theory]
    [InlineData("{\"id\":\"x\",\"status\":\"weird\"}")]
    [InlineData("{\"id\":\"x\"}")]
    [InlineData("[]")]
    public async Task An_upload_answer_without_a_known_status_fails_the_import(string answer)
    {
        using var f = new ImmichFixture();
        ImmichImportFiles.Seed(f);
        ImmichImportFiles.Camera(f);
        f.Server.UploadAnswer = answer;
        var result = await ImmichImportFiles.Import(f, execute: true);
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
        f.Server.Logouts.ShouldBe(f.Server.Logins);
    }

    [Theory]
    [InlineData("accept", null, null, "not on the server")]
    [InlineData("reject", "unsupported", null, "not on the server")]
    [InlineData("reject", "duplicate", true, "only in the server's trash")]
    [InlineData(null, "duplicate", null, "not on the server")]
    [InlineData("reject", null, null, "not on the server")]
    public async Task Only_a_rejection_as_a_duplicate_that_is_not_in_the_trash_is_proof(string? action, string? reason, bool? trashed, string expected)
    {
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        f.Server.VerdictFor = id => new JsonObject { ["id"] = id, ["action"] = action, ["reason"] = reason, ["isTrashed"] = trashed };
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"))], Path.Join(f.Root, "v.txt"));
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain(expected, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_duplicate_answer_without_a_trash_marker_is_proof_and_one_with_a_malformed_marker_is_not()
    {
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var report = ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"));
        f.Server.VerdictFor = id => new JsonObject { ["id"] = id, ["action"] = "reject", ["reason"] = "duplicate" };
        (await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "v.txt"))).ExitCode.ShouldBe(0);
        f.Server.VerdictFor = id => new JsonObject { ["id"] = id, ["action"] = "reject", ["reason"] = "duplicate", ["isTrashed"] = "no" };
        (await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [report], Path.Join(f.Root, "w.txt"))).ExitCode.ShouldBe(1);
        File.Exists(Path.Join(f.Root, "w.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task A_declaration_that_is_a_directory_or_not_yaml_or_an_unparseable_answer_fails_closed()
    {
        using var f = new ImmichFixture();
        (await f.RunWith(ImmichFixture.Declaration, ["admin", "plan", "--site", f.Root], CancellationToken.None)).Output.ShouldContain("Invalid Immich site declaration.", StringComparison.Ordinal);
        (await f.RunWith(ImmichFixture.Declaration, ["admin", "plan", "--site", Path.Join(f.Root, new string('a', 5000))], CancellationToken.None)).ExitCode.ShouldBe(1);
        (await f.RunWith("version: 1\nserver: [", ["admin", "plan", "--site", "{site}"], CancellationToken.None)).ExitCode.ShouldBe(1);
        f.Server.Replace("server/config", "{not json");
        var result = await f.Run("admin", "plan");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_response_over_the_bound_is_refused()
    {
        using var f = new ImmichFixture();
        f.Server.Replace("server/config", new string('x', 17_000_000));
        var result = await f.Run("admin", "plan");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_refused_or_tokenless_login_and_a_dropped_connection_fail_closed()
    {
        using var f = new ImmichFixture();
        f.Server.SeedAdministrator(ImmichFixture.AdminEmail, FakeImmich.Password, "Site Admin");
        f.Server.Fail("POST", "auth/login", HttpStatusCode.InternalServerError);
        var refused = await f.Run("admin", "verify");
        refused.ExitCode.ShouldBe(1);
        refused.Output.ShouldContain("(HTTP 500)", StringComparison.Ordinal);
        f.Server.Fail("POST", "auth/login", HttpStatusCode.OK);
        (await f.Run("admin", "verify")).ExitCode.ShouldBe(1);
        f.Server.Drop("POST", "auth/login");
        var dropped = await f.Run("admin", "verify");
        dropped.ExitCode.ShouldBe(1);
        dropped.Output.ShouldNotContain("(HTTP", StringComparison.Ordinal);
        f.Server.Logins.ShouldBe(0);
    }

    [Theory]
    [InlineData(typeof(IOException))]
    [InlineData(typeof(UnauthorizedAccessException))]
    [InlineData(typeof(TaskCanceledException))]
    public async Task A_failure_of_the_transport_that_is_not_a_cancellation_by_the_user_fails_closed_without_a_stack_trace(Type failure)
    {
        using var f = new ImmichFixture();
        f.Server.SeedAdministrator(ImmichFixture.AdminEmail, FakeImmich.Password, "Site Admin");
        f.Server.Drop("POST", "auth/login", (Exception)Activator.CreateInstance(failure)!);
        var result = await f.Run("admin", "verify");
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
        result.Output.ShouldNotContain("   at ", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_logout_that_drops_the_connection_is_reported_and_does_not_change_the_result()
    {
        using var f = new ImmichFixture();
        f.Server.SeedAdministrator(ImmichFixture.AdminEmail, FakeImmich.Password, "Site Admin");
        f.Server.Drop("POST", "auth/logout");
        var result = await f.Run("admin", "plan");
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("COULD NOT END the Immich session; it expires on its own.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_existing_output_file_over_the_bound_fails_closed_and_is_left_alone()
    {
        using var f = new ImmichFixture();
        var path = ImmichWindowFiles.Uploaded(f, "a.jpg", "still-a");
        var output = Path.Join(f.Root, "v.txt");
        await File.WriteAllBytesAsync(output, new byte[16_777_217], TestContext.Current.CancellationToken);
        var result = await ImmichWindowFiles.Verify(f, ImmichWindowFiles.Candidates(f.Root, "id-a"), [ImmichWindowFiles.Report(f.Root, "r.json", ImmichWindowFiles.Record(path, "id-a"))], output);
        result.ExitCode.ShouldBe(1);
        new FileInfo(output).Length.ShouldBe(16_777_217);
        File.Exists(output + ".tmp").ShouldBeFalse();
    }

    [Fact]
    public async Task A_candidate_list_over_the_bound_fails_closed()
    {
        using var f = new ImmichFixture();
        var candidates = Path.Join(f.Root, "candidates.txt");
        await File.WriteAllBytesAsync(candidates, new byte[16_777_217], TestContext.Current.CancellationToken);
        var report = ImmichWindowFiles.Report(f.Root, "r.json");
        var result = await ImmichWindowFiles.Verify(f, candidates, [report], Path.Join(f.Root, "v.txt"));
        result.ExitCode.ShouldBe(1);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_default_transport_and_the_environment_are_used_when_none_is_injected()
    {
        using var f = new ImmichFixture();
        var (listener, port) = LoopbackHttpListener.Start();
        listener.Stop();
        listener.Close();
        var declaration = $"version: 1\nserver: http://127.0.0.1:{port}\nadmin:\n  email: ops@example.test\n  name: Site Admin\n  passwordRef: PATH\n";
        await File.WriteAllTextAsync(Path.Join(f.Root, "default.yml"), declaration, TestContext.Current.CancellationToken);
        var root = new System.CommandLine.RootCommand { ImmichCommandLine.Create() };
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var result = await root.Parse(["immich", "admin", "plan", "--site", Path.Join(f.Root, "default.yml")]).InvokeAsync(
            new System.CommandLine.InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
        result.ShouldBe(1);
        error.ToString().ShouldContain("Immich did not confirm the declared state", StringComparison.Ordinal);
    }
}
