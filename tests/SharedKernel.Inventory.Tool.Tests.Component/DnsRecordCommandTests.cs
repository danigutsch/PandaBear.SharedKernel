using System.CommandLine;

namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Exercises the normal site DNS command and its read-only inventory entry point.</summary>
public sealed class DnsRecordCommandTests
{
    [Fact]
    public async Task Summary_validates_the_native_declaration_without_contacting_the_server()
    {
        // Arrange
        using var root = new TemporaryDirectory();
        var path = Path.Join(root.Path, "records.yml");
        await File.WriteAllTextAsync(path, """
            technitium_dns:
              zones:
                - name: workshop.test
                  records:
                    - {name: nas.workshop.test, ip: 192.0.2.12}
                    - {name: _notes.workshop.test, type: TXT, text: "two words"}
                    - {name: _dav._tcp.workshop.test, type: SRV, priority: 2, weight: 3, port: 9143, target: nas.workshop.test.}
            """, TestContext.Current.CancellationToken);
        using var output = new InvariantStringWriter();
        using var error = new InvariantStringWriter();
        var parsed = InventoryCommandLine.Create().Parse(["dns-records", "summary", "--records", path]);

        // Act
        var exit = await parsed.InvokeAsync(new InvocationConfiguration { Output = output, Error = error, ProcessTerminationTimeout = null },
            TestContext.Current.CancellationToken);

        // Assert
        exit.ShouldBe(0, error.ToString());
        output.ToString().ShouldContain("\"zone_count\":1", StringComparison.Ordinal);
        output.ToString().ShouldContain("\"record_count\":3", StringComparison.Ordinal);
    }
}
