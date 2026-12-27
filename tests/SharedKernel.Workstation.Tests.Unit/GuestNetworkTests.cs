namespace SharedKernel.Workstation.Tests.Unit;

/// <summary>Tests the addresses of a guest, what the routes of the host mean for them, and the files and texts that come from them.</summary>
[Trait(TestTraitNames.CapabilityName, "GuestVm")]
public sealed class GuestNetworkTests
{
    private const string Bridge = "sandboxbr0";
    private const string Range = "172.30.5.0/24";

    [Theory]
    [InlineData("172.30.5.1/24", "172.30.5.1", "172.30.5.10", "172.30.5.0/24")]
    [InlineData("10.20.30.40/16", "10.20.30.40", "10.20.30.10", "10.20.0.0/16")]
    public void The_guest_takes_the_declared_host_number_of_the_bridge_range(string bridge, string host, string guest, string range)
    {
        // Arrange
        GuestNetwork expected = new(host, guest, range);

        // Act
        var network = GuestNetwork.Parse(bridge, 10);

        // Assert
        network.ShouldBe(expected);
    }

    [Theory]
    [InlineData("172.30.5.10/24")]
    [InlineData("172.30.5.1/25")]
    [InlineData("172.30.5.1")]
    [InlineData("none")]
    [InlineData("172.30.5.1/24\u001b[2J")]
    public void A_bridge_address_that_cannot_hold_the_guest_is_refused(string address)
    {
        // Arrange
        Action parse = () => GuestNetwork.Parse(address, 10);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldNotContain('\u001b');
    }

    [Theory]
    [InlineData("172.30.5.0/24", true, false)]
    [InlineData("172.30.5.128/25", true, false)]
    [InlineData("172.30.5.77", true, false)]
    [InlineData("172.30.0.0/16", false, true)]
    [InlineData("172.30.6.0/24", false, false)]
    [InlineData("128.0.0.0/1", false, true)]
    [InlineData("default", false, false)]
    public void Only_a_route_of_another_interface_inside_the_bridge_range_is_a_conflict(string destination, bool isConflict, bool isCovering)
    {
        // Arrange
        var routes = HostRoutes.Parse($$"""[{ "dst": "{{Range}}", "dev": "{{Bridge}}" }, { "dst": "{{destination}}", "dev": "vpn0" }]""");

        // Act
        var hasConflict = routes.Conflict(Bridge) is not null;
        var hasCovering = routes.Covering(Bridge, Range) is not null;

        // Assert
        hasConflict.ShouldBe(isConflict);
        hasCovering.ShouldBe(isCovering);
    }

    [Theory]
    [InlineData("0.0.0.0/1", false)]
    [InlineData("128.0.0.0/1", false)]
    [InlineData("172.16.0.0/12", true)]
    [InlineData("172.30.5.64/26", true)]
    public void Both_halves_of_a_split_default_route_count_as_the_default_route(string destination, bool isUsed)
    {
        // Arrange
        var routes = HostRoutes.Parse($$"""[{ "dst": "{{destination}}", "dev": "vpn0" }]""");

        // Act
        var used = routes.Used(Range);

        // Assert
        used.ShouldBe(isUsed ? $"the route {destination} on vpn0" : null);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""[{ "dev": "eth0" }]""")]
    [InlineData("""[{ "dst": "172.30.5.0/33" }]""")]
    [InlineData("Usage: ip")]
    public void Routes_of_another_shape_are_not_taken_as_no_routes(string json)
    {
        // Arrange
        Action parse = () => HostRoutes.Parse(json);

        // Act
        var exception = parse.ShouldThrow<InvalidOperationException>();

        // Assert
        exception.Message.ShouldBe("The routes of the host are not the JSON that ip prints.");
    }

    [Fact]
    public void The_proxy_configuration_ends_with_deny_all_and_allows_only_tunnels_to_port_443()
    {
        // Arrange
        GuestProxyFiles proxy = new("sandbox");

        // Act
        var configuration = proxy.Configuration(GuestNetwork.Parse("172.30.5.1/24", 10), 3128, ["packages.example.org", "*.cdn.example.org", "a.cdn.example.org", "cdn.example.org"]);

        // Assert
        configuration.ShouldBe(
            """
            # Managed by workstation guest-vm.
            http_port 172.30.5.1:3128
            pid_filename /run/squid/guest-sandbox.pid
            acl guest src 172.30.5.10
            acl literal dstdom_regex -n ^[0-9.]+$
            acl literal dstdom_regex -n :
            acl allowed dstdomain -n packages.example.org
            acl allowed dstdomain -n .cdn.example.org
            acl tls port 443
            http_access deny !guest
            http_access deny literal
            http_access deny !allowed
            http_access deny !tls
            acl bridge dst 172.30.5.0/24
            acl local dst 0.0.0.0/32 0.0.0.1-0.255.255.255 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.168.0.0/16 198.18.0.0/15 224.0.0.0/4 240.0.0.0/4
            acl local dst ::/128 ::1/128 64:ff9b::/96 64:ff9b:1::/48 2002::/16 fc00::/7 fe80::/10 fec0::/10 ff00::/8
            acl resolved dst all
            http_access deny bridge
            http_access deny local
            http_access deny !resolved
            http_access allow CONNECT
            http_access deny all
            cache deny all
            access_log daemon:/var/log/squid/guest-sandbox.log

            """);
    }

    [Fact]
    public void The_proxy_unit_starts_after_the_bridge_and_has_a_name_that_squid_accepts()
    {
        // Arrange
        GuestProxyFiles proxy = new("a-name-with-many-hyphens-in-it");

        // Act
        var unit = proxy.UnitContent("incus.service");

        // Assert
        unit.ShouldContain("After=incus.service network-online.target\n", StringComparison.Ordinal);
        unit.ShouldContain(" -n guestanamewithmanyhyphensinit\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("NoNewPrivileges=yes")]
    [InlineData("ProtectSystem=strict")]
    [InlineData("ReadWritePaths=-/run/squid -/var/log/squid -/var/spool/squid")]
    [InlineData("ProtectHome=yes")]
    [InlineData("PrivateTmp=yes")]
    public void The_proxy_unit_can_write_only_what_squid_needs(string setting)
    {
        // Arrange
        GuestProxyFiles proxy = new("sandbox");

        // Act
        var unit = proxy.UnitContent("incus.service");

        // Assert
        unit.Split("[Install]")[0].Split("[Service]")[1].ShouldContain($"\n{setting}\n", StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(" plain text \n", "plain text")]
    [InlineData("a\u001b[31mb", "a\\u001B[31mb")]
    [InlineData("a\\u001Bb", "a\\u005Cu001Bb")]
    [InlineData("a\u00a0b\u202ec\u0301", "a\\u00A0b\\u202Ec\\u0301")]
    [InlineData("\ud83d\ude00", "\\uD83D\\uDE00")]
    [InlineData(null, "")]
    public void Untrusted_text_is_shown_with_every_unusual_character_escaped(string? text, string expected)
    {
        // Act
        var shown = UntrustedText.Shown(text);

        // Assert
        shown.ShouldBe(expected);
    }

    [Fact]
    public void Untrusted_text_is_cut_short()
    {
        // Act
        var shown = UntrustedText.Shown(new string('a', 500));

        // Assert
        shown.ShouldBe(new string('a', 200) + "...");
    }

    [Fact]
    public void A_host_key_line_names_a_port_that_is_not_the_usual_one()
    {
        // Arrange
        var key = $"ssh-ed25519 {SshKeys.Ed25519(1)}";

        // Act
        var line = GuestHostKey.Line("172.30.5.10", 2222, key + " root@sandbox\n");

        // Assert
        line.ShouldBe($"[172.30.5.10]:2222 {key}\n");
    }

    [Fact]
    public void The_local_and_broadcast_routes_of_the_bridge_itself_are_no_range_of_it()
    {
        // Arrange
        var routes = HostRoutes.Parse(
            """
            [
              { "dst": "172.30.5.0/24", "dev": "sandboxbr0" },
              { "type": "local", "dst": "172.30.5.1", "dev": "sandboxbr0", "table": "local" },
              { "type": "broadcast", "dst": "172.30.5.255", "dev": "sandboxbr0", "table": "local" },
              { "type": "local", "dst": "127.0.0.0/8", "dev": "lo", "table": "local" }
            ]
            """);

        // Act
        var conflict = routes.Conflict(Bridge);
        var covering = routes.Covering(Bridge, Range);

        // Assert
        conflict.ShouldBeNull();
        covering.ShouldBeNull();
    }

    [Theory]
    [InlineData("\"52\"")]
    [InlineData("52")]
    public void A_wider_route_of_another_table_can_take_the_traffic_of_the_bridge(string table)
    {
        // Arrange
        var routes = HostRoutes.Parse($$"""[{ "dst": "{{Range}}", "dev": "{{Bridge}}" }, { "dst": "172.16.0.0/12", "dev": "vpn0", "table": {{table}} }]""");

        // Act
        var note = routes.Covering(Bridge, Range);

        // Assert
        note.ShouldBe(
            "The route 172.16.0.0/12 on vpn0 in the table 52 contains the range 172.30.5.0/24 of the bridge sandboxbr0. The routing rules of the host decide whether it takes that traffic.");
    }

    [Fact]
    public void A_route_that_can_take_the_traffic_is_named_before_one_that_cannot()
    {
        // Arrange
        var routes = HostRoutes.Parse("""[{ "dst": "172.16.0.0/12", "dev": "lan0" }, { "dst": "172.16.0.0/12", "dev": "vpn0", "table": "52" }]""");

        // Act
        var note = routes.Covering(Bridge, Range);

        // Assert
        note.ShouldNotBeNull().ShouldContain("on vpn0 in the table 52", StringComparison.Ordinal);
    }
}
