using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;

namespace SharedKernel.ServiceDefaults;

/// <summary>Puts <see cref="StoppingRefusalMiddleware"/> in front of the application's own pipeline.</summary>
/// <param name="lifetime">The lifetime of the host.</param>
/// <param name="refusal">What to refuse; never <see cref="StoppingRefusal.None"/>.</param>
internal sealed class StoppingRefusalStartupFilter(IHostApplicationLifetime lifetime, StoppingRefusal refusal) : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(rest => StoppingRefusalMiddleware.Create(rest, refusal, lifetime.ApplicationStopping));
        next(app);
    };
}
