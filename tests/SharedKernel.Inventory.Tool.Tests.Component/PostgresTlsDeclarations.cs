namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Declarations that sit on each side of every limit of the PostgreSQL TLS declaration.</summary>
public static class PostgresTlsDeclarations
{
    private const string Names = "Declare between one and sixteen distinct names.";
    private const string Subject = "subject is a common name of at most 64 letters, digits, '-', '_' and '.'.";
    private const string Name = "A name must be a DNS name or an IP address.";

    /// <summary>Gets declarations that are accepted, one per limit.</summary>
    public static IEnumerable<object[]> Accepted()
    {
        yield return [Write("a", Join(Enumerable.Range(1, 16).Select(static n => $"h{n}.example.test")), 30)];
        yield return [Write(new string('s', 64), "192.0.2.34", 30)];
        yield return [Write("a", Join([DnsName(253)]), 30)];
        yield return [Write("a", Join([new string('l', 63) + ".example.test"]), 30)];
        yield return [Write("a", "a-b.example.test", 1)];
        yield return [Write("a", "a", 3650)];
        yield return [Write("a", "2001:db8::34", 30)];
    }

    /// <summary>Gets declarations that are refused, each with the exact reason.</summary>
    public static IEnumerable<object[]> Refused()
    {
        yield return [Write("a", Join(Enumerable.Range(1, 17).Select(static n => $"h{n}.example.test")), 30), Names];
        yield return [Write("a", Join([]), 30), Names];
        yield return [Write("a", "a.example.test, A.EXAMPLE.TEST", 30), Names];
        yield return [Write(new string('s', 65), "192.0.2.34", 30), Subject];
        yield return [Write("a b", "192.0.2.34", 30), Subject];
        yield return [Write("a", Join([DnsName(254)]), 30), Name];
        yield return [Write("a", Join([new string('l', 64) + ".example.test"]), 30), Name];
        yield return [Write("a", "-bad.example.test", 30), Name];
        yield return [Write("a", "bad-.example.test", 30), Name];
        yield return [Write("a", "a..example.test", 30), Name];
        yield return [Write("a", "a_b.example.test", 30), Name];
        yield return [Write("a", "192.0.2.01", 30), "An address must be written in its canonical form."];
        yield return [Write("a", "192.0.2.34", 0), "days must be at least 1."];
    }

    private static string Write(string subject, string names, int days) => $"version: 1\nsubject: {subject}\nnames: [{names}]\ndays: {days}\n";

    private static string Join(IEnumerable<string> names) => string.Join(", ", names);

    private static string DnsName(int length) => string.Join('.', new string('x', 63), new string('y', 63), new string('z', 63), new string('w', length - 192));
}
