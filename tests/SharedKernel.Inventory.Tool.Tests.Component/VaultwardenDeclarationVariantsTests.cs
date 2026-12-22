namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that every accepted spelling of the declaration is read as intended and that the remaining malformed ones are refused before any request.</summary>
public sealed class VaultwardenDeclarationVariantsTests
{
    [Theory]
    [InlineData("version: 1", "deviceId: my-device.01_x\nversion: 1")]
    [InlineData("kdf: {type: argon2id, iterations: 2, memoryMiB: 16, parallelism: 1}", "kdf: {type: pbkdf2}")]
    [InlineData("kdf: {type: argon2id, iterations: 2, memoryMiB: 16, parallelism: 1}", "kdf: {type: pbkdf2, iterations: 600000}")]
    [InlineData("register: true", "register: true\n  maxMemoryMiB: 512")]
    [InlineData("{name: beta login, secret", "{name: beta login, kind: login, notes: a note, secret")]
    [InlineData("create: true", "create: false")]
    [InlineData("kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token", "kind: note, secret: \"app.sops.yaml#vault.alpha\", field: token, notes: x")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"https://beta.example.test/a#frag\"")]
    [InlineData("uri: \"https://beta.example.test\"", "uri: \"HTTP://beta.example.test:8080/x?y=1\"")]
    public async Task An_accepted_spelling_is_planned(string from, string to)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenFixture.Declaration.Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Fact]
    public async Task A_declaration_that_starts_with_a_byte_order_mark_is_read()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", "﻿" + VaultwardenFixture.Declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(0, result.Output);
    }

    [Theory]
    [InlineData("version: 1", "deviceId: 'bad id!'\nversion: 1")]
    [InlineData("version: 1", "deviceId: ''\nversion: 1")]
    [InlineData("iterations: 2, memoryMiB: 16, parallelism: 1", "iterations: 2, parallelism: 1")]
    [InlineData("iterations: 2, memoryMiB: 16, parallelism: 1", "iterations: 2, memoryMiB: 16")]
    [InlineData("iterations: 2, memoryMiB: 16", "memoryMiB: 16")]
    [InlineData("register: true", "register: maybe")]
    [InlineData("passwordRef: MASTER_REF", "passwordRef: 1MASTER")]
    [InlineData("passwordRef: MASTER_REF", "passwordRef: MASTER-REF")]
    public async Task A_malformed_spelling_is_refused_before_any_request(string from, string to)
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", VaultwardenFixture.Declaration.Replace(from, to, StringComparison.Ordinal));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2, result.Output);
        f.Server.Requests.ShouldBeEmpty();
        f.Transports.ShouldBe(0);
    }

    [Fact]
    public async Task A_declaration_without_items_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();
        var head = VaultwardenFixture.Declaration[..VaultwardenFixture.Declaration.IndexOf("items:", StringComparison.Ordinal)];

        // Act
        var result = await f.Run("plan", head + "items: []\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2, result.Output);
        f.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_missing_declaration_file_is_refused()
    {
        // Arrange
        using var f = new VaultwardenFixture();

        // Act
        var result = await f.Run("plan", "version: 1\n");

        // Assert
        result.ShouldNotLeakSecrets();
        result.ShouldNotHaveWrittenUnlessApplying();
        result.ExitCode.ShouldBe(2, result.Output);
    }
}
