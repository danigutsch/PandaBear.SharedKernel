namespace SharedKernel.Documentation.Tests.Unit;

/// <summary>A fictional venue dashboard that follows the dashboard contract.</summary>
internal static class VenueDashboard
{
    /// <summary>The dashboard JSON.</summary>
    public const string Json = """
        {
          "uid": "venue-rooms",
          "panels": [
            { "id": 1, "type": "text", "title": "About", "options": { "content": "Purpose Audience Decision" } },
            {
              "id": 2, "type": "timeseries", "title": "Open rooms", "description": "Rooms open now.",
              "fieldConfig": { "defaults": { "unit": "short" } }, "verify": "idle-ok",
              "datasource": { "type": "prometheus", "uid": "Prometheus" },
              "targets": [ { "expr": "sum by (venue) (venue_rooms_open{room=~\"a|b\"})", "refId": "A" } ]
            }
          ]
        }
        """;
}
