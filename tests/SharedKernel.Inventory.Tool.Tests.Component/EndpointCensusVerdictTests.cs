using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how a census is judged against the declared policy, without any socket.</summary>
public sealed class EndpointCensusVerdictTests
{
    private static readonly ListenerClassifier Classifier = new([IPNetwork.Parse("100.64.0.0/10")]);

    [Theory]
    [InlineData("22", 22, true)]
    [InlineData("22", 23, false)]
    [InlineData("20000-20010", 20000, true)]
    [InlineData("20000-20010", 20010, true)]
    [InlineData("20000-20010", 20011, false)]
    [InlineData("20000-20010", 19999, false)]
    public void An_expectation_covers_a_port_or_an_inclusive_range(string key, int port, bool covered)
    {
        // Act, Assert
        new ListenerExpectation(key, "a reason").Covers(port).ShouldBe(covered);
    }

    [Theory]
    [InlineData("22", true)]
    [InlineData("1-65535", true)]
    [InlineData("65536", false)]
    [InlineData("0", false)]
    [InlineData("20-10", false)]
    [InlineData("a-b", false)]
    [InlineData("1-2-3", false)]
    [InlineData("", false)]
    public void An_expectation_key_is_a_port_or_an_ordered_range(string key, bool valid)
    {
        // Act, Assert
        ListenerExpectation.IsKey(key).ShouldBe(valid);
    }

    [Fact]
    public void A_declared_socket_and_a_switched_port_are_never_findings_and_a_switched_port_is_never_stale()
    {
        // Arrange
        var policy = new ListenerPolicy([new("10.0.0.5", 9100)], [], [], [new("2049", "only while the file service runs")]);

        // Act, Assert
        ListenerVerdict.Judge(new HashSet<ListenerSocket> { new("10.0.0.5", 9100), new("0.0.0.0", 2049) }, policy, Classifier).ShouldBeEmpty();
        ListenerVerdict.Judge(new HashSet<ListenerSocket>(), policy, Classifier).ShouldBeEmpty();
    }

    [Fact]
    public void A_declaration_for_one_address_does_not_declare_the_same_port_on_another()
    {
        // Arrange
        var policy = new ListenerPolicy([new("10.0.0.5", 9100)], [], [], []);

        // Act
        var findings = ListenerVerdict.Judge(new HashSet<ListenerSocket> { new("0.0.0.0", 9100) }, policy, Classifier);

        // Assert
        findings.ShouldHaveSingleItem().Kind.ShouldBe("undeclared");
    }

    [Fact]
    public void A_plain_expectation_does_not_answer_for_a_globally_routable_ipv6_socket_and_a_stale_ipv6_entry_is_named()
    {
        // Arrange
        var policy = new ListenerPolicy([], [new("443", "public web")], [new("8443", "public api")], []);

        // Act
        var findings = ListenerVerdict.Judge(new HashSet<ListenerSocket> { new("::", 443), new("0.0.0.0", 443) }, policy, Classifier);

        // Assert
        findings.Select(static f => (f.Kind, f.Subject)).ShouldBe([("undeclared_v6", "[::]:443"), ("stale", "8443")]);
        findings[1].Detail.ShouldContain("expected on IPv6", StringComparison.Ordinal);
    }

    [Fact]
    public void Loopback_and_tailnet_sockets_are_pinned_and_a_port_that_is_also_reachable_is_not()
    {
        // Arrange
        var census = new HashSet<ListenerSocket> { new("127.0.0.1", 5432), new("100.100.1.1", 443), new("0.0.0.0", 22), new("127.0.0.1", 22) };

        // Act, Assert
        ListenerVerdict.Pinned(census, Classifier).ShouldBe([443, 5432]);
        ListenerVerdict.Join([443, 5432]).ShouldBe("443, 5432");
    }

    [Fact]
    public void Each_connection_outcome_is_described_apart()
    {
        // Act, Assert
        ListenerProbe.Describe(ListenerState.Open).ShouldBe("open");
        ListenerProbe.Describe(ListenerState.Refused).ShouldBe("closed (refused)");
        ListenerProbe.Describe(ListenerState.Timeout).ShouldBe("no answer (filtered or dropped)");
        ListenerProbe.Describe(ListenerState.Error).ShouldBe("unproven (the network failed)");
    }
}
