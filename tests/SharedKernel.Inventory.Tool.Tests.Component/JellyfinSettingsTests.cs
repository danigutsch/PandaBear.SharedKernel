using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that declared settings converge, that nothing undeclared is changed and that a whole-document write carries every other member over.</summary>
public sealed class JellyfinSettingsTests
{
    [Fact]
    public async Task A_matching_server_has_no_drift_even_when_lists_come_back_in_another_order()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();

        // Act
        var result = await f.Run("verify");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task One_wrong_setting_yields_a_plan_naming_only_that_setting()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["KnownProxies"] = new JsonArray();

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0);
        var lines = result.Output.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        lines.ShouldHaveSingleItem().ShouldStartWith("PENDING network.KnownProxies: server has [], declared [\"192.0.2.10\"]", StringComparison.Ordinal);
        var verification = await f.Run("verify");
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(1);
    }

    [Fact]
    public async Task An_extra_entry_nobody_declared_is_drift_and_so_is_a_duplicate()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["KnownProxies"] = new JsonArray("192.0.2.10", "10.255.255.1");

        // Act, Assert
        var planned = await f.Run("plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldContain("network.KnownProxies", StringComparison.Ordinal);
        f.Server.Network["KnownProxies"] = new JsonArray("192.0.2.10", "192.0.2.10");
        var replanned = await f.Run("plan");
        replanned.ShouldNotLeakSecrets();
        replanned.ShouldNotHaveWrittenUnlessApplying();
        replanned.Output.ShouldContain("network.KnownProxies", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_member_the_server_does_not_report_is_drift_not_a_crash()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network.Remove("AutoDiscovery");

        // Act
        var result = await f.Run("plan");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0);
        result.Output.ShouldContain("network.AutoDiscovery: server has absent, declared false", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Apply_replaces_the_whole_document_but_carries_every_undeclared_member_over()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["EnableUPnP"] = true;
        f.Server.Network["InternalHttpPort"] = 9096;
        f.Server.Network["CertificatePath"] = "/config/cert.pfx";
        f.Server.EncodingDocument["EnableThrottling"] = false;
        f.Server.EncodingDocument["H264Crf"] = 19;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("CONVERGED network.EnableUPnP", StringComparison.Ordinal);
        result.Output.ShouldContain("CONVERGED encoding.EnableThrottling", StringComparison.Ordinal);
        f.Server.Network["EnableUPnP"]!.GetValue<bool>().ShouldBeFalse();
        f.Server.Network["InternalHttpPort"]!.GetValue<int>().ShouldBe(9096);
        f.Server.Network["CertificatePath"]!.GetValue<string>().ShouldBe("/config/cert.pfx");
        f.Server.Network["EnableIPv4"]!.GetValue<bool>().ShouldBeTrue();
        f.Server.EncodingDocument["H264Crf"]!.GetValue<int>().ShouldBe(19);
        f.Server.Writes.Select(static request => request.Path).ShouldBe(["/System/Configuration/network", "/System/Configuration/encoding"]);
    }

    [Fact]
    public async Task Apply_writes_nothing_when_the_server_already_agrees_and_leaves_undeclared_sections_alone()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["InternalHttpPort"] = 9096;

        // Act, Assert
        var applied = await f.Run("apply");
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Server.Writes.ShouldBeEmpty();
        var data = JellyfinFixture.Declaration.Replace("encoding:\n  enableThrottling: true\n  enableSegmentDeletion: true\n  hardwareDecodingCodecs: [h264, hevc]\n", string.Empty, StringComparison.Ordinal);
        data.ShouldNotBe(JellyfinFixture.Declaration);
        f.Server.EncodingDocument["EnableThrottling"] = false;
        var dataApply = await f.Run("apply", data);
        dataApply.ShouldNotLeakSecrets();
        dataApply.ShouldNotHaveWrittenUnlessApplying();
        dataApply.ExitCode.ShouldBe(0);
        f.Server.EncodingDocument["EnableThrottling"]!.GetValue<bool>().ShouldBeFalse();
        f.Server.Writes.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_server_that_acknowledges_a_write_it_ignored_fails_the_independent_readback()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["EnableUPnP"] = true;
        f.Server.IgnoreWrites = true;

        // Act
        var result = await f.Run("apply");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(1);
        result.Output.ShouldContain("DRIFT network.EnableUPnP", StringComparison.Ordinal);
        result.Output.ShouldContain("independent readback after apply did not match", StringComparison.Ordinal);
    }

    [Fact]
    public async Task Text_and_flag_settings_of_the_encoding_document_converge_like_the_others()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();

        // Act
        var data = JellyfinFixture.Declaration.Replace("hardwareDecodingCodecs: [h264, hevc]", "hardwareDecodingCodecs: [h264, hevc]\n  hardwareAccelerationType: qsv\n  qsvDevice: /dev/dri/renderD128\n  enableHardwareEncoding: true", StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(JellyfinFixture.Declaration);
        var plan = await f.Run("plan", data);
        plan.ShouldNotLeakSecrets();
        plan.ShouldNotHaveWrittenUnlessApplying();
        plan.Output.ShouldContain("encoding.HardwareAccelerationType: server has absent, declared \"qsv\"", StringComparison.Ordinal);
        var applied = await f.Run("apply", data);
        applied.ShouldNotLeakSecrets();
        applied.ShouldNotHaveWrittenUnlessApplying();
        applied.ExitCode.ShouldBe(0);
        f.Server.EncodingDocument["QsvDevice"]!.GetValue<string>().ShouldBe("/dev/dri/renderD128");
        f.Server.EncodingDocument["EnableHardwareEncoding"]!.GetValue<bool>().ShouldBeTrue();
        var verification = await f.Run("verify", data);
        verification.ShouldNotLeakSecrets();
        verification.ShouldNotHaveWrittenUnlessApplying();
        verification.ExitCode.ShouldBe(0);
    }

    [Fact]
    public async Task A_declared_empty_list_means_none_and_an_undeclared_entry_is_drift()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();

        // Act
        var data = JellyfinFixture.Declaration.Replace("knownProxies: [192.0.2.10]", "knownProxies: []", StringComparison.Ordinal);

        // Assert
        var declaredEmpty = await f.Run("plan", data);
        declaredEmpty.ShouldNotLeakSecrets();
        declaredEmpty.ShouldNotHaveWrittenUnlessApplying();
        declaredEmpty.Output.ShouldContain("network.KnownProxies: server has [\"192.0.2.10\"], declared []", StringComparison.Ordinal);
        f.Server.Network["KnownProxies"] = new JsonArray(JsonValue.Create<string?>(null));
        var replanned = await f.Run("plan", data);
        replanned.ShouldNotLeakSecrets();
        replanned.ShouldNotHaveWrittenUnlessApplying();
        replanned.Output.ShouldContain("network.KnownProxies", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_declared_null_member_is_never_written_over_a_value_the_server_holds()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["EnableUPnP"] = null;

        // Act, Assert
        var absent = await f.Run("plan");
        absent.ShouldNotLeakSecrets();
        absent.ShouldNotHaveWrittenUnlessApplying();
        absent.Output.ShouldContain("network.EnableUPnP: server has absent, declared false", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_list_where_the_declaration_has_a_flag_is_drift()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        f.Server.Network["EnableUPnP"] = new JsonArray();

        // Act, Assert
        var planned = await f.Run("plan");
        planned.ShouldNotLeakSecrets();
        planned.ShouldNotHaveWrittenUnlessApplying();
        planned.Output.ShouldContain("network.EnableUPnP", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_host_name_is_a_valid_known_proxy()
    {
        // Arrange
        using var f = JellyfinFixture.Converged();
        var data = JellyfinFixture.Declaration.Replace("knownProxies: [192.0.2.10]", "knownProxies: [proxy.example.test]", StringComparison.Ordinal);

        // Act
        var result = await f.Run("plan", data);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("declared [\"proxy.example.test\"]", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_document_that_declares_nothing_is_refused()
    {
        // Arrange
        using var f = new JellyfinFixture();

        // Act
        var data = JellyfinFixture.Declaration.Replace("encoding:\n  enableThrottling: true\n  enableSegmentDeletion: true\n  hardwareDecodingCodecs: [h264, hevc]\n", "encoding: {}\n", StringComparison.Ordinal);

        // Assert
        data.ShouldNotBe(JellyfinFixture.Declaration);
        var result = await f.Run("plan", data);
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.Output.ShouldContain("encoding must declare at least one setting", StringComparison.Ordinal);
        f.Transports.ShouldBe(0);
    }
}
