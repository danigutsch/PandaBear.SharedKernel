namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the authoritative record dispatcher, natural-key updates, safe planning and independent results.</summary>
public sealed class DnsRecordFlowTests
{
    [Fact]
    public async Task Initial_plan_only_reads_native_state_and_logs_out()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones(null);
        f.Ok();

        // Act
        var (exit, result, error) = await f.Invoke("plan");

        // Assert
        exit.ShouldBe(0, error);
        result["plan"]!["missing_records"]!.AsArray().Count.ShouldBe(4);
        f.Queries.ShouldBeEmpty();
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldBe(["/api/user/login", "/api/zones/list", "/api/zones/records/get", "/api/user/logout"]);
        f.Api.Requests[0].Body.ShouldContain("pass=disposable-pass", StringComparison.Ordinal);
        f.Api.Requests[1].Message.Headers.Authorization!.Scheme.ShouldBe("Bearer");
    }

    [Fact]
    public async Task Apply_refetches_every_created_record_and_reads_the_separate_authoritative_listener()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones(null);
        f.Ok(5);
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A, DnsRecordFixture.Txt, DnsRecordFixture.Srv, DnsRecordFixture.Disabled);
        f.Ok();

        // Act
        var (exit, result, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(0, error);
        result["actions"]!.AsArray().Count.ShouldBe(5);
        result["dns_mismatches"]!.AsArray().ShouldBeEmpty();
        f.Api.Requests.Count(r => r.PathAndQuery == "/api/zones/records/add" && r.Body!.Contains("overwrite=false", StringComparison.Ordinal)).ShouldBe(4);
        f.Queries.Count.ShouldBe(4);
        f.Queries.All(q => q.ArgumentList.Contains("@192.0.2.13") && q.ArgumentList.Contains("8053") && q.ArgumentList.Contains("+norecurse")
            && q.Environment.Keys.All(k => k is "LC_ALL" or "SystemRoot")).ShouldBeTrue();
    }

    [Fact]
    public async Task Updates_use_current_record_data_and_separate_replacement_fields_for_each_type()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A.Replace(".12", ".99", StringComparison.Ordinal), DnsRecordFixture.Txt.Replace("lut", "ils", StringComparison.Ordinal),
            DnsRecordFixture.Srv.Replace("9143", "9178", StringComparison.Ordinal), DnsRecordFixture.Disabled);
        f.Ok(3);
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A, DnsRecordFixture.Txt, DnsRecordFixture.Srv, DnsRecordFixture.Disabled);
        f.Ok();

        // Act
        var (exit, result, error) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(0, error);
        result["actions"]!.AsArray().Count.ShouldBe(3);
        var writes = f.Api.Requests.Where(r => r.PathAndQuery == "/api/zones/records/update").Select(r => r.Body!).ToArray();
        writes[0].ShouldContain("ipAddress=192.0.2.99", StringComparison.Ordinal);
        writes[0].ShouldContain("newIpAddress=192.0.2.12", StringComparison.Ordinal);
        writes[1].ShouldContain("text=sails", StringComparison.Ordinal);
        writes[1].ShouldContain("newText=salut", StringComparison.Ordinal);
        writes[2].ShouldContain("port=9178", StringComparison.Ordinal);
        writes[2].ShouldContain("newPort=9143", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("verify", 1)]
    [InlineData("apply", 0)]
    public async Task Unmanaged_answers_are_reported_with_allowance_reasons_and_are_never_deleted(string mode, int expected)
    {
        // Arrange
        using var f = new DnsRecordFixture();
        var entries = new[] { DnsRecordFixture.A, DnsRecordFixture.Txt, DnsRecordFixture.Srv, DnsRecordFixture.Disabled,
            DnsRecordFixture.A.Replace("nas.", "lease-73.", StringComparison.Ordinal), DnsRecordFixture.A.Replace("nas.", "unknown.", StringComparison.Ordinal),
            """{"name":"workshop.test","type":"SOA"}""" };
        f.Login();
        f.Zones("Primary");
        f.Records(entries);
        if (mode == "apply")
        {
            f.Zones("Primary");
            f.Records(entries);
        }

        f.Ok();

        // Act
        var (exit, result, error) = await f.Invoke(mode);

        // Assert
        exit.ShouldBe(expected, error);
        result["plan"]!["unmanaged_records"]!.AsArray().Count.ShouldBe(1);
        result["plan"]!["unmanaged_allowed_records"]![0]!["allowed_by"]!.GetValue<string>().ShouldBe("DHCP");
        f.Api.Requests.Select(r => r.PathAndQuery).ShouldNotContain("/api/zones/records/delete");
    }

    [Fact]
    public async Task A_matching_API_cannot_hide_a_different_authoritative_answer()
    {
        // Arrange
        using var f = new DnsRecordFixture { WrongOwner = "nas.workshop.test." };
        f.Login();
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A, DnsRecordFixture.Txt, DnsRecordFixture.Srv, DnsRecordFixture.Disabled);
        f.Ok();

        // Act
        var (exit, result, _) = await f.Invoke("verify");

        // Assert
        exit.ShouldBe(1);
        result["plan"]!["ok"]!.GetValue<bool>().ShouldBeTrue();
        result["dns_mismatches"]![0]!["name"]!.GetValue<string>().ShouldBe("nas.workshop.test");
    }

    [Fact]
    public async Task A_secondary_zone_is_reported_without_any_mutation_or_direct_query()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones("Secondary");
        f.Ok();

        // Act
        var (exit, result, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(1);
        result["plan"]!["wrong_zone_type"]!.AsArray().Count.ShouldBe(1);
        f.Queries.ShouldBeEmpty();
        f.Api.Requests.Count.ShouldBe(3);
    }

    [Fact]
    public async Task An_ambiguous_managed_rrset_blocks_all_updates_and_additions()
    {
        // Arrange
        using var f = new DnsRecordFixture();
        f.Login();
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A, DnsRecordFixture.A.Replace(".12", ".92", StringComparison.Ordinal));
        f.Ok();

        // Act
        var (exit, result, _) = await f.Invoke("apply");

        // Assert
        exit.ShouldBe(1);
        result["plan"]!["ambiguous_records"]!.AsArray().Count.ShouldBe(1);
        result["plan"]!["missing_records"]!.AsArray().Count.ShouldBe(3);
        result.ContainsKey("actions").ShouldBeFalse();
    }
    [Fact]
    public async Task A_reversed_range_in_an_owner_glob_matches_nothing_without_hiding_unmanaged_records()
    {
        // Arrange
        using var f = new DnsRecordFixture("lease-[z-a].workshop.test");
        f.Login();
        f.Zones("Primary");
        f.Records(DnsRecordFixture.A.Replace("nas.", "lease-7.", StringComparison.Ordinal));
        f.Ok();

        // Act
        var (exit, result, error) = await f.Invoke("plan");

        // Assert
        exit.ShouldBe(0, error);
        result["plan"]!["unmanaged_records"]!.AsArray().Count.ShouldBe(1);
        result["plan"]!["unmanaged_allowed_records"]!.AsArray().Count.ShouldBe(0);
    }

}
