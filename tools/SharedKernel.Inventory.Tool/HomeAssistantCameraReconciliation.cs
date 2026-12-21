using System.Text.Json.Nodes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Plans, creates and independently confirms the declared camera entry through the REST config flow.</summary>
internal sealed class HomeAssistantCameraReconciliation(HomeAssistantContext context)
{
    private const string Handler = "mjpeg";

    /// <summary>Reads the existing entries to decide whether to act; an existing entry of the same title makes a rerun a no-op.</summary>
    /// <exception cref="InvalidDataException">A credential is missing or the appliance refused the camera.</exception>
    /// <exception cref="ReadbackMismatchException">The fresh readback does not show the entry.</exception>
    public async Task<int> Execute(string verb, CancellationToken ct)
    {
        var camera = context.Site.Camera ?? throw new InvalidDataException("No camera is declared.");
        // WHY: Neither the application password nor the address is ever invented: absence stops the run before any request.
        var password = context.Credential(camera.PasswordRef);
        // WHY: Listing entries needs no privilege upstream; adding one through the config flow needs an administrator.
        var role = verb == "apply" ? HomeAssistantRole.Administrator : HomeAssistantRole.Reader;
        var entries = Entries(await context.Authenticate(role, ct).ConfigureAwait(false));
        var titles = await entries.Titles(Handler, ct).ConfigureAwait(false);
        if (titles.Contains(camera.Name))
        {
            await context.Output.WriteLineAsync("No changes.".AsMemory(), ct).ConfigureAwait(false);
            return 0;
        }

        await context.Output.WriteLineAsync("create: camera entry".AsMemory(), ct).ConfigureAwait(false);
        if (verb != "apply")
        {
            return verb == "verify" ? 1 : 0;
        }

        await Create(entries, camera, password, ct).ConfigureAwait(false);
        var readback = Entries(await context.Login(role, ct).ConfigureAwait(false));
        var readbackTitles = await readback.Titles(Handler, ct).ConfigureAwait(false);
        if (!readbackTitles.Contains(camera.Name))
        {
            throw new ReadbackMismatchException("Independent entry readback did not confirm the change.");
        }

        await context.Output.WriteLineAsync("Camera verified.".AsMemory(), ct).ConfigureAwait(false);
        return 0;
    }

    private HomeAssistantEntries Entries(string token) => new(context.Http, context.Site.Origin, token);

    /// <exception cref="InvalidDataException">Home Assistant answered the submitted camera with a form instead of an entry; the flow is aborted.</exception>
    private static async Task Create(HomeAssistantEntries entries, HomeAssistantCameraSite camera, string password, CancellationToken ct)
    {
        var (stream, still) = camera.Urls();
        var flow = await entries.Start(Handler, ct).ConfigureAwait(false);
        var values = new JsonObject
        {
            ["name"] = camera.Name,
            ["mjpeg_url"] = stream,
            ["still_image_url"] = still,
            ["username"] = camera.Username,
            ["password"] = password,
            ["verify_ssl"] = camera.VerifyCertificate
        };
        if (!await entries.Finish(flow, values, ct).ConfigureAwait(false))
        {
            // WHY: An unreachable camera is answered with a form and an error; reading that as success would report a camera nobody sees.
            await entries.Abort(flow, ct).ConfigureAwait(false);
            throw new InvalidDataException("Home Assistant refused the camera.");
        }
    }
}
