namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every part of a declaration is validated completely before a credential is read or a request is sent.</summary>
public sealed class ImmichDeclarationTests
{
    [Theory]
    [InlineData("    - bob@example.test", "    - ALICE@example.test")]
    [InlineData("    - bob@example.test", "    - \"@example.test\"")]
    [InlineData("    - bob@example.test", "    - \"bob@\"")]
    [InlineData("    - bob@example.test", "    - a@b@example.test")]
    [InlineData("    - bob@example.test", "    - \"bob @example.test\"")]
    [InlineData("  name: Site Admin", "  name: \" Site Admin\"")]
    [InlineData("  name: Site Admin", "  name: Site Admin\n  unknown: 1")]
    [InlineData("  deviceId: test-device", "  deviceId: \" padded\"")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  maxFileMiB: 0")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  maxFileMiB: 2000000")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  maxFileMiB: many")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  minUploadMiBPerSecond: 0")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  minUploadMiBPerSecond: 5000")]
    [InlineData("    - \"@eaDir\"", "    - \"@eaDir\"\n    - \"@eaDir\"")]
    [InlineData("    - \"@eaDir\"", "    - a/b")]
    [InlineData("    - \"@eaDir\"", "    - \"..\"")]
    [InlineData("    - \"@eaDir\"", "    - a\\\\b")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  window:\n    fileField: a\n    identifierField: a")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  window:\n    failureFields: []")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  window:\n    fileField: \" padded\"")]
    [InlineData("  deviceId: test-device", "  deviceId: test-device\n  window:\n    unknown: x")]
    [InlineData("  apiKeyRef: IMMICH_KEY_REF", "  apiKeyRef: KEY=literal")]
    [InlineData("server: https://photos.example.test", "server: not a url")]
    [InlineData("server: https://photos.example.test", "server: ftp://photos.example.test")]
    [InlineData("  machineLearning:\n    urls:\n      - http://ml.example.test:3003", "  machineLearning:\n    urls:\n      - [nested]")]
    public async Task An_invalid_declaration_is_refused_before_any_credential_or_request(string from, string to)
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var result = await f.RunWith(ImmichDeclarations.Replace(from, to), ["admin", "plan", "--site", "{site}"], CancellationToken.None);

        // Assert
        result.ExitCode.ShouldBe(2, result.Output);
        result.Output.ShouldContain("Invalid Immich site declaration", StringComparison.Ordinal);
        f.SecretReads.ShouldBe(0);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_loopback_origin_may_skip_transport_security_and_a_declaration_that_is_not_utf8_is_refused()
    {
        // Arrange
        using var f = new ImmichFixture();

        // Act
        var local = await f.RunWith(ImmichDeclarations.Replace("server: https://photos.example.test", "server: http://127.0.0.1:2283"), ["admin", "plan", "--site", "{site}"], CancellationToken.None);

        // Assert
        local.ExitCode.ShouldBe(0, local.Output);
        var path = Path.Join(f.Root, "binary.yml");
        await File.WriteAllBytesAsync(path, [0xFF, 0xFE, 0xFD], TestContext.Current.CancellationToken);
        var binary = await f.RunWith(ImmichFixture.Declaration, ["admin", "plan", "--site", path], CancellationToken.None);
        binary.ExitCode.ShouldBe(2);
        binary.Output.ShouldContain("Invalid Immich site declaration: The declaration is not valid UTF-8.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_commands_work_with_their_default_operators_and_name_a_missing_declaration()
    {
        // Arrange
        using var f = new ImmichFixture();
        var root = new System.CommandLine.RootCommand { ImmichCommandLine.Create() };

        // Act, Assert
        foreach (var arguments in new[] { new[] { "immich", "admin", "plan" }, ["immich", "photos", "verify-window", "--candidates", "c", "--reports", "r", "--out", "o"], ["immich", "photos", "import", "--source", f.Source] })
        {
            using var output = new InvariantStringWriter();
            using var error = new InvariantStringWriter();
            var result = await root.Parse([.. arguments, "--site", Path.Join(f.Root, "absent.yml")]).InvokeAsync(
                new System.CommandLine.InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null }, TestContext.Current.CancellationToken);
            result.ShouldBe(2);
            error.ToString().ShouldContain("Invalid Immich site declaration.", StringComparison.Ordinal);
        }
    }
}
