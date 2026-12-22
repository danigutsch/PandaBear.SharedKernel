namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves the scoped recovery override: only declared names, only the recovery's own child zone, and a read-back after every change.</summary>
public sealed class DnsRecoveryTests
{
    [Fact]
    public async Task Plan_reports_the_missing_child_zone_and_changes_nothing()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["zone"]!.GetValue<string>().ShouldBe("vault.example.test");
        result.Report["create"]!.GetValue<bool>().ShouldBeTrue();
        result.Report["converged"]!.GetValue<bool>().ShouldBeFalse();
        result.Report["current"].ShouldBeNull();
        result.Report["record"]!["ip"]!.GetValue<string>().ShouldBe("192.0.2.33");
        result.Report["record"]!["ttl"]!.GetValue<int>().ShouldBe(30);
        result.Report["record"]!["comments"]!.GetValue<string>().ShouldBe(DnsRecoveryFixture.Owner);
        fixture.Server.Writes.Where(path => path != "user/login").ShouldBeEmpty();
        fixture.Server.Zones.ShouldBeEmpty();
    }

    [Fact]
    public async Task Verify_fails_before_apply_and_succeeds_after()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act, Assert
        var drifted = await fixture.Run("verify");
        drifted.ShouldNotLeakSecrets();
        drifted.Exit.ShouldBe(1);
        var applied = await fixture.Run("apply", ack: true);
        applied.ShouldNotLeakSecrets();
        applied.Exit.ShouldBe(0);
        var verified = await fixture.Run("verify");
        verified.ShouldNotLeakSecrets();

        verified.Exit.ShouldBe(0, verified.Error);
        verified.Report!["converged"]!.GetValue<bool>().ShouldBeTrue();
    }

    [Fact]
    public async Task Apply_creates_a_primary_child_zone_with_one_owned_record_and_reads_it_back()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["converged"]!.GetValue<bool>().ShouldBeTrue();
        result.Report["create"]!.GetValue<bool>().ShouldBeFalse();
        var zone = fixture.Server.Zones.ShouldHaveSingleItem();
        zone.Key.ShouldBe("vault.example.test");
        zone.Value.Type.ShouldBe("Primary");
        var record = zone.Value.Records.Where(item => item.Type == "A").ShouldHaveSingleItem();
        (record.Data, record.Ttl, record.Comments, record.Disabled).ShouldBe(("192.0.2.33", 30, DnsRecoveryFixture.Owner, false));
        fixture.Server.Requests.Count(request => request.Path == "zones/create").ShouldBe(1);
        fixture.Reads.ShouldBe(["RECOVERY_TEST_PASSWORD"]);
    }

    [Fact]
    public async Task A_second_apply_changes_nothing()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act, Assert
        var applied = await fixture.Run("apply", ack: true);
        applied.ShouldNotLeakSecrets();
        applied.Exit.ShouldBe(0);
        var before = fixture.Server.Requests.Count(request => request.Path.StartsWith("zones/records/a", StringComparison.Ordinal) || request.Path == "zones/create");

        var result = await fixture.Run("apply", ack: true);
        result.ShouldNotLeakSecrets();

        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Requests.Count(request => request.Path.StartsWith("zones/records/a", StringComparison.Ordinal) || request.Path == "zones/create").ShouldBe(before);
    }

    [Fact]
    public async Task Pointing_the_name_at_the_primary_replaces_only_the_owned_record_and_restores_nothing_else()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act, Assert
        var applied = await fixture.Run("apply", ack: true);
        applied.ShouldNotLeakSecrets();
        applied.Exit.ShouldBe(0);
        fixture.Server.AddOverride("auth.example.test", "192.0.2.33");

        var released = await fixture.Run("apply", target: "primary", ack: true);
        released.ShouldNotLeakSecrets();

        released.Exit.ShouldBe(0, released.Error);
        fixture.Server.Zones["vault.example.test"].Address.Data.ShouldBe("192.0.2.34");
        fixture.Server.Zones["auth.example.test"].Address.Data.ShouldBe("192.0.2.33");
        fixture.Server.Zones.Keys.Order().ToArray().ShouldBe(["auth.example.test", "vault.example.test"]);
        fixture.Server.Requests.Count(request => request.Path == "zones/records/update").ShouldBe(1);
        fixture.Server.Requests.Any(request => request.Path.Contains("delete", StringComparison.OrdinalIgnoreCase)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_drifted_time_to_live_is_corrected_in_place()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.AddOverride("vault.example.test", "192.0.2.33", ttl: 3600);

        var plan = await fixture.Run("plan");
        plan.ShouldNotLeakSecrets();

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        plan.Report!["converged"]!.GetValue<bool>().ShouldBeFalse();
        plan.Report["current"]!["ttl"]!.GetValue<int>().ShouldBe(3600);
        result.Exit.ShouldBe(0, result.Error);
        fixture.Server.Zones["vault.example.test"].Address.Ttl.ShouldBe(30);
    }

    [Fact]
    public async Task Apply_without_the_acknowledgement_is_refused_before_any_credential_or_request()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("--ack");
        fixture.ShouldNotHaveBeenContacted();
    }

    [Theory]
    [InlineData("other", "standby")]
    [InlineData("vault", "elsewhere")]
    [InlineData("vault.example.test", "standby")]
    public async Task A_name_or_target_outside_the_declaration_is_refused_before_any_credential_or_request(string service, string target)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("apply", service, target, ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.ShouldNotHaveBeenContacted();
        fixture.Server.Zones.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_parent_zone_of_another_type_is_never_converted()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Add("vault.example.test", "Secondary");

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("enabled Primary");
        fixture.Server.Zones["vault.example.test"].Type.ShouldBe("Secondary");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("zones/create");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("zones/records/add");
    }

    [Fact]
    public async Task A_disabled_child_zone_is_refused()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.AddOverride("vault.example.test", "192.0.2.33").Disabled = true;

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("enabled Primary");
    }

    [Theory]
    [InlineData("other-comment")]
    [InlineData(null)]
    public async Task A_record_that_the_recovery_does_not_own_is_never_overwritten(string? comment)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.AddOverride("vault.example.test", "192.0.2.99", comments: comment);

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("does not own");
        fixture.Server.Zones["vault.example.test"].Address.Data.ShouldBe("192.0.2.99");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("zones/records/update");
    }

    [Theory]
    [InlineData("AAAA")]
    [InlineData("TXT")]
    public async Task A_child_zone_with_another_record_type_is_refused(string type)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.AddOverride("vault.example.test", "192.0.2.33").Records.Add(new() { Name = "vault.example.test", Type = type, Data = "x" });

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("does not own");
    }

    [Fact]
    public async Task A_second_address_record_or_one_below_the_apex_is_refused()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        var zone = fixture.Server.AddOverride("vault.example.test", "192.0.2.33");
        zone.Records.Add(new() { Name = "vault.example.test", Type = "A", Comments = DnsRecoveryFixture.Owner, Data = "192.0.2.35" });
        using var other = new DnsRecoveryFixture();
        other.Server.AddOverride("vault.example.test", "192.0.2.33").Address.Name = "www.vault.example.test";

        // Act, Assert
        var applied = await fixture.Run("apply", ack: true);
        applied.ShouldNotLeakSecrets();
        applied.Exit.ShouldBe(2);
        var otherApplied = await other.Run("apply", ack: true);
        otherApplied.ShouldNotLeakSecrets();
        otherApplied.Exit.ShouldBe(2);
    }

    [Fact]
    public async Task A_write_that_does_not_take_effect_fails_the_read_back()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.IgnoreWrites = true;

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("Recovery DNS failed", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_wrong_password_changes_nothing_and_a_retry_with_the_right_one_succeeds()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        var refused = await fixture.Run("apply", ack: true, password: "wrong-secret");
        refused.ShouldNotLeakSecrets();

        // Act
        var retry = await fixture.Run("apply", ack: true);

        // Assert
        retry.ShouldNotLeakSecrets();
        refused.ShouldRefuse("Recovery DNS failed");
        retry.Exit.ShouldBe(0, retry.Error);
        fixture.Server.Zones.Count.ShouldBe(1);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("CHANGE_ME")]
    public async Task A_missing_or_placeholder_credential_stops_before_any_request(string? password)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("plan", password: password);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("credential is missing");
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_transport_failure_prints_a_fixed_message_and_no_server_text()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Faults.Add("zones/list");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        result.Error.Trim().ShouldBe("Recovery DNS failed; inspect the secondary DNS server securely. No automatic rollback was performed.");
    }

    [Fact]
    public async Task An_invalid_declaration_is_rejected_before_any_request()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run("plan", declaration: DnsRecoveryFixture.Declaration.Replace("ttl: 30", "ttl: 0", StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("Invalid recovery DNS declaration");
        fixture.ShouldNotHaveBeenContacted();
    }

    [Theory]
    [InlineData("zones/list", """{"status":"ok","response":{}}""")]
    [InlineData("zones/list", """{"status":"ok","response":{"zones":[{"type":"Primary"}]}}""")]
    [InlineData("zones/list", """{"status":"ok","response":{"zones":[null]}}""")]
    [InlineData("zones/records/get", """{"status":"ok","response":{}}""")]
    [InlineData("zones/records/get", """{"status":"ok","response":{"records":[{"name":"vault.example.test"}]}}""")]
    public async Task An_incomplete_native_answer_fails_with_a_fixed_message(string path, string body)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.AddOverride("vault.example.test", "192.0.2.33");
        fixture.Server.Overrides[path] = (System.Net.HttpStatusCode.OK, body);

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("Recovery DNS failed");
    }

    [Theory]
    [InlineData("""{"name":"vault.example.test","type":"A","ttl":30,"comments":"recovery-test-v1","rData":{}}""")]
    [InlineData("""{"name":"vault.example.test","type":"A","comments":"recovery-test-v1","rData":{"ipAddress":"192.0.2.33"}}""")]
    public async Task An_address_record_that_cannot_be_read_is_not_the_recoverys_own(string record)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Add("vault.example.test");
        fixture.Server.Overrides["zones/records/get"] = (System.Net.HttpStatusCode.OK, $$$"""{"status":"ok","response":{"records":[{"name":"vault.example.test","type":"SOA"},{{{record}}}]}}""");

        // Act
        var result = await fixture.Run("apply", ack: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldRefuse("does not own");
        fixture.Server.Requests.Select(request => request.Path).ShouldNotContain("zones/records/update");
    }

    [Fact]
    public async Task A_zone_name_is_compared_without_case_or_a_trailing_dot()
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();
        fixture.Server.Overrides["zones/list"] = (System.Net.HttpStatusCode.OK, """{"status":"ok","response":{"zones":[{"name":"Vault.Example.Test.","type":"Primary"}]}}""");
        fixture.Server.Overrides["zones/records/get"] = (System.Net.HttpStatusCode.OK,
            """{"status":"ok","response":{"records":[{"name":"vault.example.test.","type":"A","ttl":30,"comments":" recovery-test-v1 ","rData":{"ipAddress":"192.0.2.33"}}]}}""");

        // Act
        var result = await fixture.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("verify")]
    [InlineData("apply")]
    public async Task A_run_without_a_target_is_refused_before_any_credential_or_request(string verb)
    {
        // Arrange
        using var fixture = new DnsRecoveryFixture();

        // Act
        var result = await fixture.Run(verb, ack: true, omitTarget: true);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(1);
        result.Error.ShouldContain("--target", StringComparison.Ordinal);
        fixture.Reads.ShouldBeEmpty();
    }
}
