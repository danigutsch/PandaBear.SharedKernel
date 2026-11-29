using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Http;

namespace SharedKernel.AspNetCore.RateLimiting.Redis.Tests.Integration;

/// <summary>Runs the shared remote-IP policy in two replicas that count in the real Redis server, through the rate-limiting middleware.</summary>
public sealed class RedisReplicaQuotaTests(RedisServerFixture redis)
{
    [Fact]
    public async Task Two_replicas_admit_a_client_up_to_one_allowance_and_keep_its_address_out_of_redis()
    {
        // Arrange
        var ct = TestContext.Current.CancellationToken;
        var connectionString = await redis.GetConnectionString(ct);
        await using var replicas = await RedisReplicas.Connect(connectionString);
        await using var firstReplica = new RedisPolicyReplica(connectionString, replicas.KeyPrefix);
        await using var secondReplica = new RedisPolicyReplica(connectionString, replicas.KeyPrefix);
        var first = await firstReplica.Send("203.0.113.9");
        var second = await secondReplica.Send("203.0.113.9");

        // Act
        var third = await firstReplica.Send("203.0.113.9");
        var otherClient = await secondReplica.Send("2001:db8::7");

        // Assert
        first.StatusCode.ShouldBe(StatusCodes.Status200OK);
        second.StatusCode.ShouldBe(StatusCodes.Status200OK, "the second replica spends from the allowance in Redis");
        third.StatusCode.ShouldBe(StatusCodes.Status429TooManyRequests, "the two replicas together spent the client's allowance");
        var retryAfterSeconds = int.Parse(third.Headers.RetryAfter.ToString(), CultureInfo.InvariantCulture);
        retryAfterSeconds.ShouldBeInRange(1, 60, "the client retries when the shared window resets");
        otherClient.StatusCode.ShouldBe(StatusCodes.Status200OK, "each client has an allowance of its own");
        var keys = replicas.Keys();
        keys.Count.ShouldBe(2, "one key per client");
        keys.ShouldAllSatisfy(key =>
        {
            key.ShouldMatch($"^{Regex.Escape(replicas.KeyPrefix)}{RedisPolicyReplica.PolicyName}:[0-9a-f]{{32}}$");
            key.ShouldNotContain("203.0.113.9", "Redis never holds an IPv4 client address");
            key.ShouldNotContain("2001:db8", "Redis never holds an IPv6 client address");
        });
    }
}
