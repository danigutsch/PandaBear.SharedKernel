using System.Text.Json;
using SharedKernel.Testing;

namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>The fake Grafana instances and the output writers one query-verifier test shares; it disposes all of them.</summary>
internal sealed class GrafanaVerifierScenario : IDisposable
{
    private readonly List<FakeGrafana> _grafanas = [];

    /// <summary>Gets the writer that receives the verifier's standard output.</summary>
    public InvariantStringWriter Output { get; } = new();

    /// <summary>Gets the writer that receives the verifier's standard error.</summary>
    public InvariantStringWriter Error { get; } = new();

    /// <summary>Starts a fake Grafana that serves the venue dashboard as file-provisioned.</summary>
    /// <param name="series">The number of series every query returns.</param>
    /// <param name="mode">The verification mode the panel declares.</param>
    /// <param name="datasourceType">The datasource type the panel queries.</param>
    /// <param name="failQueries">Whether every query answers with HTTP 500.</param>
    /// <param name="expression">The query expression, or <see langword="null"/> for the dashboard's own.</param>
    /// <returns>The fake Grafana.</returns>
    public FakeGrafana Provisioned(int series, string mode = "data", string datasourceType = "prometheus", bool failQueries = false, string? expression = null) =>
        Add(new FakeGrafana(provisioned: true, series, mode, datasourceType, failQueries, expression));

    /// <summary>Starts a fake Grafana whose dashboard is not file-provisioned.</summary>
    /// <param name="series">The number of series every query returns.</param>
    /// <returns>The fake Grafana.</returns>
    public FakeGrafana Unprovisioned(int series) => Add(new FakeGrafana(provisioned: false, series));

    /// <summary>Verifies the dashboards of one fake Grafana with the standard query clock and the scenario's writers.</summary>
    /// <param name="grafana">The fake Grafana to verify against.</param>
    /// <param name="dashboardUid">The UID to verify, or <see langword="null"/> for all provisioned dashboards.</param>
    /// <param name="checkedIn">The checked-in dashboards keyed by UID, or <see langword="null"/> for none.</param>
    /// <returns>The titles of the failed verifications.</returns>
    public async Task<IReadOnlyList<string>> Verify(FakeGrafana grafana, string? dashboardUid, IReadOnlyDictionary<string, JsonDocument>? checkedIn = null)
    {
        ArgumentNullException.ThrowIfNull(grafana);
        var verifier = new GrafanaQueryVerifier(grafana.Client, FakeGrafana.Address, 1_000_000, Output, Error);
        return await verifier.Verify(dashboardUid, checkedIn ?? new Dictionary<string, JsonDocument>(), TestContext.Current.CancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var grafana in _grafanas)
        {
            grafana.Dispose();
        }

        Output.Dispose();
        Error.Dispose();
    }

    private FakeGrafana Add(FakeGrafana grafana)
    {
        _grafanas.Add(grafana);
        return grafana;
    }
}
