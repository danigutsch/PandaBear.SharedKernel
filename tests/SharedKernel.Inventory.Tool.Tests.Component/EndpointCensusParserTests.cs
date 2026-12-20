namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Proves how the census of each tool is read: wildcards in both families, zones, and rows that are not listening sockets.</summary>
public sealed class EndpointCensusParserTests
{
    [Fact]
    public void An_ss_census_expands_the_star_wildcard_to_both_families_and_drops_truncated_rows()
    {
        // Arrange
        const string Text = """
            LISTEN 0 128 *:22 *:*
            LISTEN 0 128 [::]:111 [::]:*
            LISTEN 0 4096 127.0.0.53%lo:53 0.0.0.0:*
            LISTEN 0 128 [fe80::1%eth0]:8080 [::]:*
            LISTEN 0 128 10.0.0.5:9100 0.0.0.0:*
            LISTEN 0 128 0.0.0.0:70000 0.0.0.0:*
            LISTEN 0 128 :443 0.0.0.0:*
            LISTEN 0 128 truncated
            ESTAB 0 0 10.0.0.5:22 10.0.0.9:5000
            """;

        // Act
        var found = ListenerCensusParser.Parse(Text, "ss").Select(static s => s.Label).Order(StringComparer.Ordinal).ToArray();

        // Assert
        found.ShouldBe(["0.0.0.0:22", "10.0.0.5:9100", "127.0.0.53:53", "[::]:111", "[::]:22", "[fe80::1]:8080"]);
    }

    [Fact]
    public void A_netstat_census_reads_only_listening_rows_and_the_protocol_names_the_wildcard_family()
    {
        // Arrange
        const string Text = """
            Active Internet connections (including servers)
            Proto Recv-Q Send-Q  Local Address          Foreign Address        (state)
            tcp4       0      0  *.22                   *.*                    LISTEN
            tcp6       0      0  *.443                  *.*                    LISTEN
            tcp46      0      0  *.80                   *.*                    LISTEN
            tcp4       0      0  127.0.0.1.8080         *.*                    LISTEN
            tcp6       0      0  fe80::1%lo0.5000       *.*                    LISTEN
            tcp        0      0  *.7000                 *.*                    LISTEN
            tcp4       0      0  10.0.0.5.22            10.0.0.9.51000         ESTABLISHED
            udp4       0      0  *.5353                 *.*                    LISTEN
            tcp4       0      0  noport                 *.*                    LISTEN
            tcp4       0      0  *.22
            """;

        // Act
        var found = ListenerCensusParser.Parse(Text, "netstat").Select(static s => s.Label).Order(StringComparer.Ordinal).ToArray();

        // Assert
        found.ShouldBe(["*:7000", "0.0.0.0:22", "0.0.0.0:80", "127.0.0.1:8080", "[::]:443", "[::]:80", "[fe80::1]:5000"]);
    }

    [Fact]
    public void A_socket_prints_its_address_with_brackets_only_for_ipv6()
    {
        // Act, Assert
        new ListenerSocket("10.0.0.5", 22).Label.ShouldBe("10.0.0.5:22");
        new ListenerSocket("::", 22).Label.ShouldBe("[::]:22");
    }
}
