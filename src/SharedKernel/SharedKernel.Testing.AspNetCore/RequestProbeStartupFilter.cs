// Adapted from ViajantesTurismo under its MIT license. See LICENSE.ViajantesTurismo.txt.

using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Builder;

namespace SharedKernel.Testing.AspNetCore;

/// <summary>Adds an outermost middleware that feeds a <see cref="RequestLifetimeProbe"/> for the observed request.</summary>
public sealed class RequestProbeStartupFilter(RequestLifetimeProbe probe) : IStartupFilter
{
    /// <summary>Registers the filter for the probe.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="services" /> is <see langword="null" />.</exception>
    public static void Register(IServiceCollection services, RequestLifetimeProbe probe)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddSingleton<IStartupFilter>(new RequestProbeStartupFilter(probe));
    }

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return app =>
        {
            app.Use(async (context, pipeline) =>
            {
                if (!context.Request.Path.Value!.EndsWith(probe.PathSuffix, StringComparison.Ordinal))
                {
                    await pipeline(context).ConfigureAwait(false);
                    return;
                }

                probe.OnStarted();
                await using var registration = context.RequestAborted.Register(probe.OnAborted).ConfigureAwait(false);
                var originalBody = context.Request.Body;
                using var observedBody = new ReadObservingStream(
                    async (buffer, cancellationToken) =>
                    {
                        try
                        {
                            return await originalBody.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
                        }
                        catch (Microsoft.AspNetCore.Connections.ConnectionResetException)
                        {
                            // WHY: Kestrel cancels the request token on another thread, so the reset can be seen first.
                            probe.OnAborted();
                            throw;
                        }
                    },
                    probe.OnRead);
                context.Request.Body = observedBody;
                context.Response.OnCompleted(() =>
                {
                    probe.OnFinished(context.Response.StatusCode);
                    return Task.CompletedTask;
                });
                try
                {
                    await pipeline(context).ConfigureAwait(false);
                }
                finally
                {
                    context.Request.Body = originalBody;
                }
            });
            next(app);
        };
    }
}
