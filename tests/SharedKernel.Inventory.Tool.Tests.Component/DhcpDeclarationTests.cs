using System.Globalization;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves that a DHCP declaration is validated completely before any credential is read or any request is sent.</summary>
public sealed class DhcpDeclarationTests
{
    [Theory]
    [InlineData("  dnsServers: [192.0.2.53, 192.0.2.54]", "  dnsServers: []")]
    [InlineData("  dnsServers: [192.0.2.53, 192.0.2.54]", "  dnsServers: [192.0.2.53, 192.0.2.53]")]
    [InlineData("  dnsServers: [192.0.2.53, 192.0.2.54]", "  dnsServers: [dns.example.test]")]
    [InlineData("  startingAddress: 192.0.2.100", "  startingAddress: 192.0.2.200")]
    [InlineData("  startingAddress: 192.0.2.100", "  startingAddress: 192.0.2")]
    [InlineData("  leaseTimeDays: 2", "  leaseTimeDays: 0")]
    [InlineData("  leaseTimeDays: 2", "  leaseTimeDays: 400")]
    [InlineData("  name: lan", "  name: \"lan,other\"")]
    [InlineData("  domainName: lan.example.test", "  domainName: .lan.example.test")]
    [InlineData("  domainName: lan.example.test", "  domainName: LAN.example.test")]
    [InlineData("cutover: true", "cutover: yes")]
    [InlineData("cutover: true", "extra: 1\ncutover: true")]
    [InlineData("version: 1", "version: 2")]
    [InlineData("  hostNetwork: true", "  hostNetwork: maybe")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "02:11:22:33:44:56", ip: 192.0.2.10}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:5", ip: 192.0.2.10}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:56", ip: 192.0.2.150}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00-11-22-33-44-58", ip: 192.0.2.12}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:56", ip: 192.0.2.11}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: ""}""")]
    [InlineData("""{mac: "00:11:22:33:44:56", ip: 192.0.2.10, hostName: printer, comments: office}""", """{mac: "00:11:22:33:44:56", ip: 192.0.2.10, speed: fast}""")]
    public async Task An_invalid_declaration_is_refused_before_any_credential_or_request(string original, string replacement)
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var declaration = DhcpFixture.Declaration.Replace(original, replacement, StringComparison.Ordinal);

        // Assert
        declaration.ShouldNotBe(DhcpFixture.Declaration);

        var result = await fixture.Run("apply", declaration);
        result.ShouldNotLeakSecrets();

        result.ShouldRefuse("Invalid Technitium DHCP declaration");
        fixture.ShouldNotHaveBeenContacted();
    }

    [Fact]
    public async Task A_reservation_list_over_the_bound_is_refused()
    {
        // Arrange
        using var fixture = new DhcpFixture();
        var lines = Enumerable.Range(0, 1025).Select(index => string.Create(CultureInfo.InvariantCulture, $"    - {{mac: \"00:00:{index / 256:x2}:{index % 256:x2}:00:00\", ip: 198.51.{index / 256}.{index % 256}}}"));
        var declaration = DhcpFixture.Declaration[..DhcpFixture.Declaration.IndexOf("  reservations:", StringComparison.Ordinal)] + "  reservations:\n" + string.Join('\n', lines);

        // Act
        var result = await fixture.Run("summary", declaration);

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
    }

    [Fact]
    public async Task An_empty_declaration_file_is_refused()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var result = await fixture.Run("summary", "");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(2);
        fixture.Server.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Summary_prints_the_declaration_without_a_credential_or_a_request()
    {
        // Arrange
        using var fixture = new DhcpFixture();

        // Act
        var result = await fixture.Run("summary");

        // Assert
        result.ShouldNotLeakSecrets();
        result.Exit.ShouldBe(0, result.Error);
        result.Report!["cutover"]!.GetValue<bool>().ShouldBeTrue();
        result.Report!.Macs("scope", "reservations").ShouldBe(["00:11:22:33:44:56", "00:11:22:33:44:58"]);
        result.Report!["scope"]!["fields"]!["dnsServers"]!.GetValue<string>().ShouldBe("192.0.2.53,192.0.2.54");
        fixture.ShouldNotHaveBeenContacted();
    }
}
