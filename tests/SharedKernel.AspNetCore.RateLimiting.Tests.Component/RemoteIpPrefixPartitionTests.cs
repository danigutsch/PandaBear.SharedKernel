using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;

namespace SharedKernel.AspNetCore.RateLimiting.Tests.Component;

/// <summary>Tests that the remote-IP policies partition IPv6 clients by network prefix and IPv4 clients by address.</summary>
public sealed class RemoteIpPrefixPartitionTests
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(1);

    [Fact]
    public async Task The_shared_policy_gives_the_addresses_of_one_ipv6_64_prefix_one_allowance()
    {
        // Arrange
        var store = new InMemorySharedFixedWindowStore();
        await using var host = new SharedPolicyHost(store);
        var first = await host.Send("2001:db8:1:2::1");
        var second = await host.Send("2001:db8:1:2:aaaa:bbbb:cccc:dddd");

        // Act
        var third = await host.Send("2001:db8:1:2:ffff:ffff:ffff:ffff");
        var otherPrefix = await host.Send("2001:db8:1:3::1");

        // Assert
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        second.StatusCode.ShouldBe(StatusCodes.Status200OK);
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "a client that holds a /64 spends one allowance from every address in it");
        otherPrefix.StatusCode.ShouldBe(StatusCodes.Status200OK, "another /64 is another client");
        store.Keys.Distinct(StringComparer.Ordinal).Count().ShouldBe(2, "the store holds one key per prefix, not one per address");
    }

    [Fact]
    public async Task The_process_local_policy_gives_the_addresses_of_one_ipv6_64_prefix_one_allowance()
    {
        // Arrange
        await using var host = new SharedPolicyHost(
            store: null,
            registerSharedRateLimiting: false,
            addPolicy: static options => options.AddRemoteIpFixedWindowPolicy(SharedPolicyHost.PolicyName, permitLimit: 2, Window));
        var first = await host.Send("2001:db8:1:2::1");
        var second = await host.Send("2001:db8:1:2:aaaa:bbbb:cccc:dddd");

        // Act
        var third = await host.Send("2001:db8:1:2:ffff:ffff:ffff:ffff");
        var otherPrefix = await host.Send("2001:db8:1:3::1");

        // Assert
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        second.StatusCode.ShouldBe(StatusCodes.Status200OK);
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "a client that holds a /64 spends one allowance from every address in it");
        otherPrefix.StatusCode.ShouldBe(StatusCodes.Status200OK, "another /64 is another client");
    }

    [Fact]
    public async Task Ipv4_and_ipv4_mapped_addresses_stay_whole()
    {
        // Arrange
        await using var host = new SharedPolicyHost(
            store: null,
            registerSharedRateLimiting: false,
            addPolicy: static options => options.AddRemoteIpFixedWindowPolicy(SharedPolicyHost.PolicyName, permitLimit: 1, Window, ipv6PrefixLength: 8));
        var first = await host.Send("203.0.113.9");

        // Act
        var neighbour = await host.Send("203.0.113.10");
        var mappedNeighbour = await host.Send("::ffff:203.0.113.11");
        var mappedFirst = await host.Send("::ffff:203.0.113.9");

        // Assert
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        neighbour.StatusCode.ShouldBe(StatusCodes.Status200OK, "an IPv4 address is one client, whatever the IPv6 prefix length");
        mappedNeighbour.StatusCode.ShouldBe(StatusCodes.Status200OK, "an IPv4-mapped address is its IPv4 address, not part of an IPv6 prefix");
        mappedFirst.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "an IPv4-mapped address spends the allowance of its IPv4 address");
    }

    [Theory]
    [InlineData(48, "2001:db8:1:2::1", "2001:db8:1:ffff::1", "2001:db8:2::1")]
    [InlineData(56, "2001:db8:1:200::1", "2001:db8:1:2ff::1", "2001:db8:1:300::1")]
    [InlineData(128, "2001:db8::1", "2001:db8::1", "2001:db8::2")]
    public async Task The_ipv6_prefix_length_is_configurable_for_both_policies(int prefixLength, string address, string samePrefix, string otherPrefix)
    {
        // Arrange
        var store = new InMemorySharedFixedWindowStore();
        await using var shared = new SharedPolicyHost(
            store,
            addPolicy: options => options.AddSharedRemoteIpFixedWindowPolicy(SharedPolicyHost.PolicyName, permitLimit: 1, Window, prefixLength));
        await using var local = new SharedPolicyHost(
            store: null,
            registerSharedRateLimiting: false,
            addPolicy: options => options.AddRemoteIpFixedWindowPolicies(
                [new RemoteIpFixedWindowRateLimitPolicy(SharedPolicyHost.PolicyName, PermitLimit: 1, Window) { IPv6PrefixLength = prefixLength }]));
        await shared.Send(address);
        await local.Send(address);

        // Act
        var sharedSame = await shared.Send(samePrefix);
        var sharedOther = await shared.Send(otherPrefix);
        var localSame = await local.Send(samePrefix);
        var localOther = await local.Send(otherPrefix);

        // Assert
        sharedSame.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);
        sharedOther.StatusCode.ShouldBe(StatusCodes.Status200OK);
        localSame.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);
        localOther.StatusCode.ShouldBe(StatusCodes.Status200OK);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(129)]
    public void A_prefix_length_outside_1_to_128_is_rejected(int prefixLength)
    {
        // Arrange
        var options = new RateLimiterOptions();
        Action local = () => options.AddRemoteIpFixedWindowPolicy("visitors", 1, Window, prefixLength);
        Action shared = () => options.AddSharedRemoteIpFixedWindowPolicy("visitors", 1, Window, prefixLength);

        // Act
        var localRejected = local.ShouldThrow<ArgumentOutOfRangeException>();
        var sharedRejected = shared.ShouldThrow<ArgumentOutOfRangeException>();

        // Assert
        localRejected.ParamName.ShouldBe("ipv6PrefixLength");
        sharedRejected.ParamName.ShouldBe("ipv6PrefixLength");
    }
}
