using System.Text;

namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which documents of SSH hosts are read, and that a refusal quotes nothing of them.</summary>
[Trait(TestTraitNames.CapabilityName, "SshClient")]
public sealed class SshHostTests
{
    private const string Secret = "synthetic-secret";

    private static readonly string Key = SshKeys.Ed25519(1);

    [Fact]
    public void A_document_supplies_every_setting()
    {
        // Arrange
        var json = $$"""
            {
              "version": 1,
              "hosts": [{ "alias": "a", "hostKeyAlias": "k", "identityFile": "id", "ed25519HostKeys": ["{{Key}}"], "hostName": "192.0.2.1",
                "user": "u", "port": 22, "serverAliveInterval": 1, "serverAliveCountMax": 2 }]
            }
            """;

        // Act
        var host = SshHost.ParseDocument(Encoding.UTF8.GetBytes(json)).ShouldHaveSingleItem();

        // Assert
        (host.Alias, host.HostKeyAlias, host.IdentityFile, host.HostName, host.User).ShouldBe(("a", "k", "id", "192.0.2.1", "u"));
        (host.Port, host.ServerAliveInterval, host.ServerAliveCountMax).ShouldBe((22, 1, 2));
        host.Ed25519HostKeys.ShouldBe([Key]);
    }

    [Theory]
    [InlineData("", "The document of SSH hosts is not valid JSON of its format. See line 1.")]
    [InlineData("{ \"synthetic-secret\": 1 }", "The document of SSH hosts is not valid JSON of its format. See line 1.")]
    [InlineData("{ \"version\": 1,\n \"hosts\": \"synthetic-secret\" }", "The document of SSH hosts is not valid JSON of its format. See line 2.")]
    [InlineData("{ \"version\": 2, \"hosts\": [] }", "The document of SSH hosts must be an object whose version is 1.")]
    [InlineData("null", "The document of SSH hosts must be an object whose version is 1.")]
    [InlineData("{ \"version\": 1, \"hosts\": [null] }", "hosts[0].alias is missing.")]
    public void Another_document_is_refused_without_a_quote(string json, string message)
    {
        // Arrange
        Action parse = () => SshHost.ParseDocument(Encoding.UTF8.GetBytes(json));

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe(message);
        exception.InnerException.ShouldBeNull();
    }

    [Theory]
    [InlineData("alias", "\"synthetic-secret*\"")]
    [InlineData("alias", "\"-synthetic-secret\"")]
    [InlineData("hostKeyAlias", "\"synthetic-secret,other\"")]
    [InlineData("identityFile", "\"synthetic-secret/../key\"")]
    [InlineData("identityFile", "\"synthetic-secret..key\"")]
    [InlineData("hostName", "\"synthetic-secret\\n  ProxyCommand other\"")]
    [InlineData("user", "\"%synthetic-secret\"")]
    [InlineData("port", "0")]
    [InlineData("port", "65536")]
    [InlineData("serverAliveInterval", "-1")]
    [InlineData("serverAliveCountMax", "-1")]
    [InlineData("ed25519HostKeys", "[]")]
    [InlineData("ed25519HostKeys", "[\"synthetic-secret\"]")]
    [InlineData("ed25519HostKeys", "[null]")]
    public void A_value_that_could_change_another_setting_is_refused_by_its_property(string property, string value)
    {
        // Arrange
        Dictionary<string, string> properties = new() { ["alias"] = "\"a\"", ["ed25519HostKeys"] = $"[\"{Key}\"]" };
        properties[property] = value;
        var members = string.Join(", ", properties.Select(static pair => $"\"{pair.Key}\": {pair.Value}"));
        Action parse = () => SshHost.ParseDocument(Encoding.UTF8.GetBytes($$"""{ "version": 1, "hosts": [{ {{members}} }] }"""));

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldStartWith("hosts[0].", StringComparison.Ordinal);
        exception.Message.ShouldContain(property, StringComparison.Ordinal);
        exception.Message.ShouldNotContain(Secret, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("a", "A", null, 1, "hosts[1].alias is used by an earlier host.")]
    [InlineData("a", "b", "A", 2, "hosts[1].ed25519HostKeys differ from those of an earlier host with the same hostKeyAlias.")]
    [InlineData("a", "b", "a", 1, null)]
    public void Hosts_must_not_contradict_each_other(string first, string second, string? keyAlias, byte key, string? expected)
    {
        // Arrange
        SshHost[] hosts =
        [
            new() { Alias = first, Ed25519HostKeys = [SshKeys.Ed25519(1)] },
            new() { Alias = second, HostKeyAlias = keyAlias, Ed25519HostKeys = [SshKeys.Ed25519(key)] },
        ];

        // Act
        var problem = SshClientText.Problem(hosts);

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData("config", "example_hosts", "fragment must be")]
    [InlineData("a/b", "example_hosts", "fragment must be")]
    [InlineData("example.conf", "known_hosts", "knownHosts must be")]
    [InlineData("example.conf", "id_example", "knownHosts must be")]
    [InlineData("example.conf", "Example.conf", "knownHosts must differ")]
    public void A_file_name_of_another_purpose_is_refused(string fragment, string knownHosts, string expected)
    {
        // Arrange
        Action create = () => _ = new SshClientStep(new SshClientDeclaration(fragment, knownHosts), [], "/home/example");

        // Act
        var exception = create.ShouldThrow<ArgumentException>();

        // Assert
        exception.Message.ShouldStartWith(expected, StringComparison.Ordinal);
    }
}
