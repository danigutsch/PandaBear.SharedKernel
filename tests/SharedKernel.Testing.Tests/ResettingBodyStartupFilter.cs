using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Connections;
using Microsoft.AspNetCore.Hosting;

namespace SharedKernel.Testing.Tests;

/// <summary>Replaces the request body with a stream whose every read fails as Kestrel's does when the client resets the connection.</summary>
internal sealed class ResettingBodyStartupFilter : IStartupFilter
{
    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next)
    {
        ArgumentNullException.ThrowIfNull(next);

        return app =>
        {
            app.Use(async (context, pipeline) =>
            {
                context.Request.Body = new ReadObservingStream(
                    (_, _) => throw new ConnectionResetException("The client closed the connection."),
                    (_, _) => { });
                await pipeline(context);
            });
            next(app);
        };
    }
}
