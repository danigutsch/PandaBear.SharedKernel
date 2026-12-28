using SharedKernel.Sandbox.Containers;

namespace SharedKernel.AI.Agents.Mcp.Tests.Unit;

/// <summary>Guards the container of a local server: what it is limited to, and which settings are refused.</summary>
public sealed class McpContainerTests
{
    private const string Hosts = "A host that a container may reach is a DNS name such as api.example.org, not an address, and without a port or a wildcard.";
    private const string Limits = "The memory and the processes of a container are above zero.";

    [Fact]
    public void A_container_without_hosts_has_no_network_and_the_default_limits()
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Command = ["serve", "--stdio"] };

        // Act
        var arguments = container.Arguments(null);

        // Assert
        arguments.ShouldBe(
        [
            "run", "--rm", "--interactive", "--pull=never", "--read-only", "--cap-drop=all", "--security-opt=no-new-privileges", "--http-proxy=false",
            "--memory=1073741824", "--memory-swap=1073741824", "--pids-limit=256", "--network=none", "--", "localhost/docs:1", "serve", "--stdio",
        ]);
        container.Problem().ShouldBeNull();
        McpContainer.Program.ShouldBe("podman");
    }

    [Fact]
    public async Task A_container_with_hosts_reaches_only_the_port_of_its_proxy_and_gets_its_own_limits()
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Memory = 64 * 1024 * 1024, Processes = 16, Hosts = ["api.example.org"] };
        await using var proxy = HostListProxy.Start(container.Hosts);
        var address = $"http://127.0.0.1:{proxy.Port}";

        // Act
        var arguments = container.Arguments(proxy);

        // Assert
        arguments.ShouldBe(
        [
            "run", "--rm", "--interactive", "--pull=never", "--read-only", "--cap-drop=all", "--security-opt=no-new-privileges", "--http-proxy=false",
            "--memory=67108864", "--memory-swap=67108864", "--pids-limit=16", $"--network=pasta:--splice-only,-T,{proxy.Port}",
            $"--env=HTTPS_PROXY={address}", $"--env=HTTP_PROXY={address}", $"--env=http_proxy={address}", $"--env=https_proxy={address}",
            "--", "localhost/docs:1",
        ]);
        container.Problem().ShouldBeNull();
    }

    [Theory]
    [InlineData("", "The container image is one name without spaces, such as ghcr.io/example/server:1.2.")]
    [InlineData("--privileged", "The container image is one name without spaces, such as ghcr.io/example/server:1.2.")]
    [InlineData("localhost/docs:1 --privileged", "The container image is one name without spaces, such as ghcr.io/example/server:1.2.")]
    [InlineData("localhost/docs:1\t", "The container image is one name without spaces, such as ghcr.io/example/server:1.2.")]
    public void An_image_that_could_be_an_option_or_two_words_is_the_problem(string image, string expected)
    {
        // Arrange
        var container = new McpContainer(image);

        // Act
        var problem = container.Problem();

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData(0L, 1, Limits)]
    [InlineData(-1L, 1, Limits)]
    [InlineData(1L, 0, Limits)]
    [InlineData(1L, -1, Limits)]
    [InlineData(1L, 1, null)]
    public void A_limit_of_zero_or_less_is_the_problem(long memory, int processes, string? expected)
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Memory = memory, Processes = processes };

        // Act
        var problem = container.Problem();

        // Assert
        problem.ShouldBe(expected);
    }

    [Theory]
    [InlineData("10.0.0.1", Hosts)]
    [InlineData("localhost", Hosts)]
    [InlineData("*.example.org", Hosts)]
    [InlineData("api.example.org:8443", Hosts)]
    [InlineData("second.example.org", null)]
    public void A_host_that_is_an_address_or_has_a_port_or_a_wildcard_is_the_problem(string host, string? expected)
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Hosts = ["api.example.org", host] };

        // Act
        var problem = container.Problem();

        // Assert
        problem.ShouldBe(expected);
    }

    [Fact]
    public void A_word_of_the_command_with_a_null_character_is_the_problem()
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Command = ["serve", "a\0b"] };

        // Act
        var problem = container.Problem();

        // Assert
        problem.ShouldBe("The command of a container has no null characters.");
    }

    [Fact]
    public void Two_containers_are_equal_when_every_setting_is()
    {
        // Arrange
        var container = new McpContainer("localhost/docs:1") { Command = ["serve"], Hosts = ["api.example.org"] };
        McpContainer[] others =
        [
            container with { Command = ["serve"], Hosts = ["api.example.org"] },
            container with { Image = "localhost/docs:2" },
            container with { Command = ["other"] },
            container with { Hosts = ["other.example.org"] },
            container with { Memory = 1 },
            container with { Processes = 1 },
        ];

        // Act
        var equal = others.Select(other => other.Equals(container) && other.GetHashCode() == container.GetHashCode()).ToArray();

        // Assert
        equal[0].ShouldBeTrue();
        others.Skip(1).Select(container.Equals).ShouldBe([false, false, false, false, false]);
        container.Equals(null).ShouldBeFalse();
    }
}
