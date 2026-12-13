namespace SharedKernel.Inventory.Tool;

/// <summary>Proves the certificate of each declared endpoint, and the log of its renewer when one is declared. Each endpoint costs one TLS handshake that sends no application data.</summary>
internal sealed class EndpointCertificateCheck(EndpointCertificateSection section, string directory, EndpointTrust trust, TimeSpan deadline, TimeProvider time, SmokeReport report)
{
    /// <summary>Runs every endpoint, in the declared order, without retrying any.</summary>
    /// <param name="ct">Cancels the probes.</param>
    internal async Task Run(CancellationToken ct)
    {
        foreach (var target in section.Targets)
        {
            var observation = await EndpointCertificateProbe.Observe(target, deadline, ct).ConfigureAwait(false);
            foreach (var verdict in EndpointCertificateVerdicts.Judge(target, observation, section, trust, time.GetUtcNow()))
            {
                await report.Add(verdict).ConfigureAwait(false);
            }

            observation.Certificate?.Dispose();
            foreach (var other in observation.Intermediates)
            {
                other.Dispose();
            }

            if (target.RenewerLog is { } log)
            {
                await report.Add(await Renewer(target, log, ct).ConfigureAwait(false)).ConfigureAwait(false);
            }
        }
    }

    private async Task<SmokeVerdict> Renewer(EndpointCertificateTarget target, EndpointRenewerLog log, CancellationToken ct)
    {
        try
        {
            var verdict = log.Judge(await EndpointFiles.ReadText(directory, log.File, ct).ConfigureAwait(false));
            return verdict with { Message = $"{target.Label}: {verdict.Message}" };
        }
        catch (IOException ex)
        {
            return SmokeVerdict.Unproven($"{target.Label}: the renewer log {log.File} could not be read ({ex.Message}); the renewal loop is unproven");
        }
    }
}
