namespace SharedKernel.Inventory.Tool.Tests.Component;

/// <summary>Builds the synthetic endpoint declarations that the tests write.</summary>
internal static class EndpointDeclarations
{
    /// <summary>Declares one certificate endpoint at <paramref name="port"/>, validated against <c>pki/ca.pem</c>.</summary>
    internal static string Certificate(int port, string thresholds = "minDays: 21", string extra = "", string trust = "trust: pki/ca.pem")
        => $"""
            version: 1
            certificates:
              {thresholds}
              {trust}
              endpoints:
                - host: 127.0.0.1
                  port: {port}
                  name: app.example.test{extra}
            """;

    /// <summary>Declares the ports that must answer and refuse, probed at the loopback address.</summary>
    internal static string Ports(int[] open, int[] closed, string census = "")
        => $"""
            version: 1
            listeners:
              address: 127.0.0.1
              open: [{string.Join(", ", open)}]
              closed: [{string.Join(", ", closed)}]{census}
            """;

    /// <summary>Declares the links of the lab domain <c>example.test</c>.</summary>
    internal static string Links(string items, string settings = "")
        => $"""
            version: 1
            links:
              domain: example.test{settings}
              items:
            {items}
            """;

    /// <summary>Declares one link of <c>app.example.test</c> at a loopback port, pinned to <c>127.0.0.1</c> and validated against <c>pki/ca.pem</c>.</summary>
    internal static string PinnedLink(int port)
        => Links($"    - url: https://app.example.test:{port}/alive\n      address: 127.0.0.1\n      status: 200\n      marker: ready", "\n  trust: pki/ca.pem");
}
