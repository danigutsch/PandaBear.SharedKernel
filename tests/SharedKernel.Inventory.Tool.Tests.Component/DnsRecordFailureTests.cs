using System.Net;
using static SharedKernel.Inventory.Tool.Tests.Component.InventoryCommandHarness;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Checks private response handling, malformed native state and optional DNS metadata.</summary>
public sealed class DnsRecordFailureTests
{
    [Theory]
    [InlineData(403, """{"status":"error","message":"private-body"}""")]
    [InlineData(200, """{"status":"ok","message":"private-body"}""")]
    [InlineData(200, """{"status":"rejected","message":"private-body"}""")]
    [InlineData(200, "private-body")]
    public async Task Login_errors_do_not_echo_the_native_response_or_password(int code, string body)
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Api.EnqueueJson((HttpStatusCode)code, body);

        // Act
        var (exit, report, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        report.Count.ShouldBe(0);
        error.ShouldNotContain("private-body", StringComparison.Ordinal);
        error.ShouldNotContain("disposable-pass", StringComparison.Ordinal);
        f.Queries.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_incomplete_live_managed_record_refuses_all_writes_and_still_closes_the_session()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones("Primary");
        f.Records("""{"name":"nas.workshop.test","type":"A","ttl":360,"rData":{}}""");
        f.Ok();

        // Act
        var (exit, _, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(2);
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldBe(["/api/user/login", "/api/zones/list", "/api/zones/records/get", "/api/user/logout"]);
    }

    [Fact]
    public async Task Native_null_metadata_is_equivalent_to_an_omitted_comment_disabled_flag_or_allowance()
    {
        // Arrange
        using var dir = new TemporaryDirectory();
        var path = Path.Join(dir.Path, "native.yml");
        await File.WriteAllTextAsync(path, """
            technitium_dns:
              zones:
                - name: workshop.test
                  allow_unmanaged: null
                  records: [{name: workshop.test, ip: 192.0.2.14, comments: null, disabled: null}]
            """, TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("dns-records", "summary", "--records", path);

        // Assert
        result.ExitCode.ShouldBe(0, result.Error);
        result.Output.ShouldContain("\"disabled\":false", StringComparison.Ordinal);
        result.Output.ShouldContain("\"comments\":null", StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_administration_origin_with_a_query_is_refused_before_sending_a_password()
    {
        // Arrange
        using var dir = new TemporaryDirectory();
        var path = Path.Join(dir.Path, "native.yml");
        await File.WriteAllTextAsync(path, DnsRecordFixture.Yaml, TestContext.Current.CancellationToken);

        // Act
        var result = await Invoke("dns-records", "plan", "--records", path, "--api", "https://workshop.test/?session=private-value", "--user", "service");

        // Assert
        result.ExitCode.ShouldBe(2);
        result.Error.ShouldContain("administration origin", StringComparison.Ordinal);
        result.Error.ShouldNotContain("private-value", StringComparison.Ordinal);
    }
}
