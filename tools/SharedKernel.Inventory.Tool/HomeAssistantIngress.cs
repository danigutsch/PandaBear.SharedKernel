namespace SharedKernel.Inventory.Tool;

/// <summary>Reads what a published address answers and waits for an appliance that restarts, judged from outside rather than from what the appliance says about itself.</summary>
internal sealed class HomeAssistantIngress(HttpClient http, HomeAssistantPolling polling)
{
    /// <summary>Home Assistant refuses a forwarded-for header from a peer it does not trust with this status; it is the whole symptom of a missing proxy setting.</summary>
    internal const int UntrustedProxy = 400;

    /// <summary>Tells whether the status shows that the gateway could not reach the appliance.</summary>
    internal static bool Unavailable(int status) => status is 502 or 503 or 504;

    /// <summary>Tells whether the status shows that the appliance trusts the proxy in front of it.</summary>
    internal static bool Trusted(int status) => status != UntrustedProxy && !Unavailable(status);

    /// <summary>Reads the status that the address answers with. Any status is an answer.</summary>
    /// <exception cref="HttpRequestException">Nothing answered.</exception>
    internal async Task<int> Status(Uri url, TimeSpan limit, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(limit);
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        try
        {
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
            return (int)response.StatusCode;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new HttpRequestException("The address did not answer in time.");
        }
    }

    /// <summary>Waits until the appliance stops answering, which proves that the restart began; reading the verdict off the instance that is being replaced would prove nothing.</summary>
    internal async Task<bool> Stopped(Uri url, CancellationToken ct)
    {
        var started = polling.Time.GetTimestamp();
        while (polling.Time.GetElapsedTime(started) < polling.Timeout)
        {
            try
            {
                _ = await Status(url, TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            }
            catch (HttpRequestException)
            {
                return true;
            }

            await Task.Delay(polling.Interval, polling.Time, ct).ConfigureAwait(false);
        }

        return false;
    }

    /// <summary>Polls until the address answers with anything but a gateway failure and returns that status.</summary>
    /// <exception cref="InvalidDataException">The address did not answer within the wait.</exception>
    internal async Task<int> Answered(Uri url, CancellationToken ct)
    {
        var started = polling.Time.GetTimestamp();
        while (polling.Time.GetElapsedTime(started) < polling.Timeout)
        {
            try
            {
                var status = await Status(url, TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
                if (!Unavailable(status))
                {
                    return status;
                }
            }
            catch (HttpRequestException)
            {
                // Down is expected, briefly.
            }

            await Task.Delay(polling.Interval, polling.Time, ct).ConfigureAwait(false);
        }

        throw new InvalidDataException("The appliance did not answer after the restart.");
    }
}
