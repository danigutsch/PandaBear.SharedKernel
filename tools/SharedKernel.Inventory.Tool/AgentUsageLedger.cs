namespace SharedKernel.Inventory.Tool;

/// <summary>Reads the usage ledger: one JSON line for each model call, appended by the agent harnesses.</summary>
internal static class AgentUsageLedger
{
    private const int MaxLedgerBytes = 67_108_864;

    /// <summary>Adds every complete line after the consumed part of the ledger. A ledger shorter than that part was emptied and is read from its start.</summary>
    /// <param name="path">The ledger file; a missing file adds nothing.</param>
    /// <param name="totals">The running totals, which also hold the consumed offset and line count.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <exception cref="FormatException">A line is not a usage record.</exception>
    public static async Task Read(string path, AgentUsageTotals totals, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            return;
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        await using (stream.ConfigureAwait(false))
        {
            if (stream.Length < totals.Offset)
            {
                totals.Offset = 0;
                totals.Lines = 0;
            }

            stream.Position = totals.Offset;
            var buffer = new byte[(int)Math.Min(stream.Length - totals.Offset, MaxLedgerBytes)];
            await stream.ReadExactlyAsync(buffer, ct).ConfigureAwait(false);
            var rest = buffer.AsMemory();
            for (var end = rest.Span.IndexOf((byte)'\n'); end >= 0; end = rest.Span.IndexOf((byte)'\n'))
            {
                totals.Add(AgentUsageLine.Parse(rest[..end]));
                totals.Offset += end + 1;
                totals.Lines++;
                rest = rest[(end + 1)..];
            }
        }
    }
}
