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
        var parsed = InventoryCommandLine.Create().Parse(["dns-records", "summary", "--records", path]);

        // Act
        var run = await InventoryCommandHarness.Capture(parsed);

        // Assert
        run.ShouldSucceed();
        run.Output.ShouldContain("\"zone_count\":1", StringComparison.Ordinal);
        run.Output.ShouldContain("\"record_count\":3", StringComparison.Ordinal);
    }
}
