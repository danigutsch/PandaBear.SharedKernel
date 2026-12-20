using System.Net;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves which sockets another machine can reach and which are on a globally routable IPv6 address.</summary>
public sealed class EndpointClassifierTests
{
    private static readonly ListenerClassifier Classifier = new([IPNetwork.Parse("100.64.0.0/10"), IPNetwork.Parse("fd7a:115c:a1e0::/48")]);

    [Theory]
    [InlineData("0.0.0.0", true)]
    [InlineData("::", true)]
    [InlineData("*", true)]
    [InlineData("192.168.1.34", true)]
    [InlineData("2606:4700::1", true)]
    [InlineData("not-an-address", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("100.101.102.103", false)]
    [InlineData("fd7a:115c:a1e0::5", false)]
    public void A_socket_is_reachable_from_the_segment_unless_it_is_loopback_or_on_the_tailnet(string address, bool reachable)
    {
        // Act, Assert
        Classifier.ReachableFromSegment(new(address, 80)).ShouldBe(reachable);
    }

    [Theory]
    [InlineData("::", true)]
    [InlineData("2606:4700::1", true)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fec0::1", false)]
    [InlineData("ff02::1", false)]
    [InlineData("::1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("10.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("*", false)]
    public void Only_the_ipv6_wildcard_and_global_ipv6_addresses_are_globally_routable(string address, bool routable)
    {
        // Act, Assert
        ListenerClassifier.GloballyRoutable(new(address, 80)).ShouldBe(routable);
    }
}
