namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the files that a declaration references are read: bounded, below the declaration, and never leaked into the transcript.</summary>
public sealed class EndpointInputFileTests
{
    [Fact]
    public async Task A_file_larger_than_one_mebibyte_is_refused()
    {
        // Arrange
        using var f = new EndpointsFixture();
        f.Write("big.txt", new string('x', 1_048_577));
        var declaration = EndpointDeclarations.Ports([], [], "\n  census:\n    file: big.txt\n    format: ss");

        // Act
        var large = await f.Run("listeners", declaration);

        // Assert
        large.ShouldNotLeakSecrets();
        large.ExitCode.ShouldBe(2);
        large.Output.ShouldContain("The file is larger than 1 MiB.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_census_directory_that_is_a_symbolic_link_is_not_followed()
    {
        // Arrange
        using var f = new EndpointsFixture();
        f.Write("elsewhere/ss.txt", "LISTEN 0 1 0.0.0.0:22 0.0.0.0:*\n");
        var directory = await EndpointInputLinks.Create(f);

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([], [], $"\n  census:\n    file: {directory}/ss.txt\n    format: ss"));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(2);
        result.Output.ShouldContain("The file cannot be read.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_census_that_is_not_utf8_text_is_unreadable_and_a_malformed_pem_block_is_refused()
    {
        // Arrange
        using var f = new EndpointsFixture();
        File.WriteAllBytes(Path.Join(f.Directory, "ss.txt"), [0xFF, 0xFE, 0xFD]);

        // Act
        var census = await f.Run("listeners", EndpointDeclarations.Ports([], [], "\n  census:\n    file: ss.txt\n    format: ss"));

        // Assert
        census.ShouldNotLeakSecrets();
        census.ExitCode.ShouldBe(2);
        census.Output.ShouldContain("The file is not UTF-8 text.", StringComparison.Ordinal);
        f.Write("ca.pem", "-----BEGIN CERTIFICATE-----\nAAAA\n-----END CERTIFICATE-----\n");
        var pem = await f.Run("certificates", EndpointDeclarations.Certificate(1, trust: "trust: ca.pem"));
        pem.ShouldNotLeakSecrets();
        pem.ExitCode.ShouldBe(2);
        pem.Output.ShouldContain("The declared CA bundle is not PEM.", StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_netstat_census_and_declared_shorthand_sockets_are_read_from_the_file()
    {
        // Arrange
        using var f = new EndpointsFixture();
        f.Write("netstat.txt", "tcp4 0 0 *.8000 *.* LISTEN\ntcp4 0 0 10.0.0.5.9100 *.* LISTEN\ntcp6 0 0 ::1.631 *.* LISTEN\n");
        const string Census = "\n  census:\n    file: netstat.txt\n    format: netstat\n    declared: [\":8000\", \"10.0.0.5:9100\", \"[::1]:631\", \"*:8000\"]\n    tailnet: [\"100.64.0.0/10\"]";

        // Act
        var result = await f.Run("listeners", EndpointDeclarations.Ports([], [], Census));

        // Assert
        result.ShouldNotLeakSecrets();
        result.ExitCode.ShouldBe(0, result.Output);
        result.Output.ShouldContain("census of 127.0.0.1: 3 listening address/port pairs, 2 reachable from the segment (8000, 9100)", StringComparison.Ordinal);
    }
}
