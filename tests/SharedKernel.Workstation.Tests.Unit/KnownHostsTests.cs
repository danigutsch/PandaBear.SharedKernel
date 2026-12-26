namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests which lines of a known-hosts file pin the key of a server. Every text is synthetic.</summary>
[Trait(TestTraitNames.CapabilityName, "Engine")]
public sealed class KnownHostsTests
{
    private const string Name = "[server.example.invalid]:2222";
    private const string Missing = ".ssh/known_hosts has no key of [server.example.invalid]:2222";
    private const string Revoked = ".ssh/known_hosts revokes a key of [server.example.invalid]:2222";

    // The Base64 of the salt "synthetic-salt-value" and of its HMAC-SHA1 with the name above.
    private const string HashedName = "|1|c3ludGhldGljLXNhbHQtdmFsdWU=|sCNrnfISuCcmz+sKarsDcquAI1s=";

    [Theory]
    [InlineData(Name)]
    [InlineData("other.example.invalid," + Name)]
    [InlineData(HashedName)]
    public void A_line_with_the_host_and_the_port_pins_the_key(string field)
    {
        // Arrange
        var text = $"# comment\n\nother.example.invalid ssh-ed25519 {SshKeys.Ed25519(1)}\n{field}\tssh-ed25519  {SshKeys.Ed25519(2)} comment\r\n";

        // Act
        var refusal = KnownHosts.Refusal(text, Name);

        // Assert
        refusal.ShouldBeNull();
    }

    [Theory]
    [InlineData("server.example.invalid")]
    [InlineData("[server.example.invalid]:2223")]
    [InlineData("server.example.invalid:2222")]
    [InlineData("[Server.example.invalid]:2222")]
    [InlineData("*")]
    [InlineData("[*.example.invalid]:2222")]
    [InlineData("!" + Name)]
    [InlineData(Name + ",!" + Name)]
    [InlineData("@cert-authority " + Name)]
    [InlineData("@unknown " + Name)]
    [InlineData("#" + Name)]
    [InlineData("\uFEFF" + Name)]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|AAAAAAAAAAAAAAAAAAAAAAAAAAA=")]
    [InlineData("|2|c3ludGhldGljLXNhbHQtdmFsdWU=|sCNrnfISuCcmz+sKarsDcquAI1s=")]
    [InlineData("|1|not base64|sCNrnfISuCcmz+sKarsDcquAI1s=")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|not-base64")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=")]
    public void Another_host_field_is_no_pin(string field)
    {
        // Arrange
        var text = $"{field} ssh-ed25519 {SshKeys.Ed25519(1)}\n";

        // Act
        var refusal = KnownHosts.Refusal(text, Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Missing, StringComparison.Ordinal);
    }

    [Fact]
    public void A_missing_pin_names_the_way_to_add_one()
    {
        // Act
        var refusal = KnownHosts.Refusal(string.Empty, Name);

        // Assert
        refusal.ShouldBe(
            $"{Missing}, and this step does not add one. Pin the key of the SSH server with a file of home-files that has the kind line and the target .ssh/known_hosts.");
    }

    [Theory]
    [InlineData("ssh-ed25519", 32)]
    [InlineData("ssh-rsa", 3, 256)]
    [InlineData("ecdsa-sha2-nistp256", 8, 65)]
    [InlineData("ecdsa-sha2-nistp384", 8, 97)]
    [InlineData("ecdsa-sha2-nistp521", 8, 133)]
    [InlineData("sk-ssh-ed25519@openssh.com", 32, 4)]
    [InlineData("sk-ecdsa-sha2-nistp256@openssh.com", 8, 65, 4)]
    public void A_whole_key_of_a_known_type_is_a_pin(string type, params int[] fields)
    {
        // Act, Assert
        KnownHosts.Refusal($"{Name} {type} {SshKeys.OfFields(type, fields)}", Name).ShouldBeNull();
    }

    [Theory]
    [InlineData("ssh-ed25519", "ssh-ed25519")]
    [InlineData("ssh-ed25519", "ssh-ed25519", 31)]
    [InlineData("ssh-ed25519", "ssh-ed25519", 32, 1)]
    [InlineData("ssh-ed25519", "ssh-rsa", 32)]
    [InlineData("ssh-rsa", "ssh-rsa", 3)]
    [InlineData("ssh-rsa", "ssh-rsa", 3, 256, 1)]
    [InlineData("ssh-other", "ssh-other", 32)]
    public void A_key_that_is_not_whole_or_not_of_the_named_type_is_no_pin(string named, string type, params int[] fields)
    {
        // Act
        var refusal = KnownHosts.Refusal($"{Name} {named} {SshKeys.OfFields(type, fields)}", Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Name)]
    [InlineData(Name + " ssh-ed25519")]
    [InlineData(Name + " ssh-ed25519 !")]
    [InlineData(Name + " ssh-ed25519 AAAAC3NzaC1lZDI1NTE5AAAAIA==")]
    [InlineData(Name + " ssh-ed25519 AAAAC3NzaC1lZDI1NTE5/////w==")]
    public void A_line_without_a_readable_key_is_no_pin(string line)
    {
        // Act
        var refusal = KnownHosts.Refusal(line, Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(Name, 2)]
    [InlineData(HashedName, 2)]
    [InlineData("!" + Name + "," + Name, 2)]
    [InlineData("*", 1)]
    [InlineData("other.example.invalid", 1)]
    public void A_revoked_line_for_the_host_or_for_its_pinned_key_refuses(string field, byte key)
    {
        // Arrange
        var text = $"{Name} ssh-ed25519 {SshKeys.Ed25519(1)}\n@revoked {field} ssh-ed25519 {SshKeys.Ed25519(key)}\n";

        // Act
        var refusal = KnownHosts.Refusal(text, Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Revoked, StringComparison.Ordinal);
    }

    [Fact]
    public void A_revoked_line_for_the_host_refuses_without_a_readable_key()
    {
        // Act
        var refusal = KnownHosts.Refusal($"{Name} ssh-ed25519 {SshKeys.Ed25519(1)}\n@revoked {Name}\n", Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Revoked, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("*")]
    [InlineData("other.example.invalid")]
    public void A_revoked_key_of_other_hosts_does_not_refuse(string field)
    {
        // Arrange
        var text = $"@revoked {field} ssh-ed25519 {SshKeys.Ed25519(2)}\n{Name} ssh-ed25519 {SshKeys.Ed25519(1)}\n";

        // Act
        var refusal = KnownHosts.Refusal(text, Name);

        // Assert
        refusal.ShouldBeNull();
    }

    [Theory]
    [InlineData("server.example.invalid", "server.example.invalid")]
    [InlineData("server.example.invalid", "|1|c3ludGhldGljLXNhbHQtdmFsdWU=|XUxnpVb6203H+ZIIxNP9vWlGV00=")]
    [InlineData("192.0.2.1", "192.0.2.1")]
    [InlineData("192.0.2.1", "|1|c3ludGhldGljLXNhbHQtdmFsdWU=|Nm0Bi7hSYuIjmX2h1mHtp1jmXGA=")]
    [InlineData("2001:db8::1", "2001:db8::1")]
    [InlineData("2001:db8::1", "[server.example.invalid]:2222,2001:db8::1")]
    [InlineData("[2001:db8::1]:2222", "[2001:db8::1]:2222")]
    [InlineData("[2001:db8::1]:2222", "|1|c3ludGhldGljLXNhbHQtdmFsdWU=|+h4eeh4zB8cZXdOo08KbnbOyZ/4=")]
    public void A_host_or_an_address_is_pinned_in_the_form_that_every_podman_finds(string name, string field)
    {
        // Act, Assert
        KnownHosts.Refusal($"{field} ssh-ed25519 {SshKeys.Ed25519(1)}", name).ShouldBeNull();
    }

    [Theory]
    [InlineData("[2001:db8::1]")]
    [InlineData("[2001:db8::1]:22")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|a/0t9LDZ9UFCcBLI6+Uo2oDnTFU=")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|7ixDdQCCN6JgaeDaLrNZt79zl8k=")]
    public void An_ipv6_address_with_the_port_22_is_no_pin_in_brackets_or_hashed(string field)
    {
        // Act
        var refusal = KnownHosts.Refusal($"{field} ssh-ed25519 {SshKeys.Ed25519(1)}", "2001:db8::1");

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(".ssh/known_hosts has no key of 2001:db8::1,", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[2001:db8::1]")]
    [InlineData("[other.example.invalid")]
    [InlineData("[other.example.invalid]:")]
    [InlineData("[other.example.invalid]:ssh")]
    [InlineData("[[other.example.invalid]]:22")]
    public void A_line_with_a_broken_bracket_is_no_pin_for_its_other_names(string broken)
    {
        // Act
        var refusal = KnownHosts.Refusal($"{Name},{broken} ssh-ed25519 {SshKeys.Ed25519(1)}", Name);

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(Missing, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2001:db8::1")]
    [InlineData("[2001:db8::1]")]
    [InlineData("[2001:db8::1]:22")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|a/0t9LDZ9UFCcBLI6+Uo2oDnTFU=")]
    [InlineData("|1|c3ludGhldGljLXNhbHQtdmFsdWU=|7ixDdQCCN6JgaeDaLrNZt79zl8k=")]
    public void A_revoked_line_refuses_an_ipv6_address_in_every_form(string field)
    {
        // Arrange
        var text = $"2001:db8::1 ssh-ed25519 {SshKeys.Ed25519(1)}\n@revoked {field} ssh-ed25519 {SshKeys.Ed25519(2)}\n";

        // Act
        var refusal = KnownHosts.Refusal(text, "2001:db8::1");

        // Assert
        refusal.ShouldNotBeNull().ShouldStartWith(".ssh/known_hosts revokes a key of 2001:db8::1,", StringComparison.Ordinal);
    }

}
