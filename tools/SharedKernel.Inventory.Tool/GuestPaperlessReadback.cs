using System.Globalization;
using SharedKernel.InfrastructureInventory;
using SharedKernel.Processes;

namespace SharedKernel.Inventory.Tool;

/// <summary>Observes the protected guest socket and hashes the original that the native document record resolves.</summary>
internal static class GuestPaperlessReadback
{
    // Django resolves the native original path, including any configured storage paths and document versions.
    private const string Inspect = """
        from pathlib import Path
        import hashlib, os, sys
        os.environ.setdefault("DJANGO_SETTINGS_MODULE", "paperless.settings")
        import django
        django.setup()
        from django.db import connection
        from documents.models import Document
        with connection.cursor() as cursor:
            cursor.execute("SELECT pg_is_in_recovery()")
            if cursor.fetchone()[0]:
                sys.exit(1)
        original = Path(Document.objects.get(pk=int(sys.argv[1])).source_path)
        root = Path("/usr/src/paperless/media")
        if not original.is_relative_to(root) or original != original.resolve(strict=True):
            sys.exit(1)
        with original.open("rb") as stream:
            if os.fstat(stream.fileno()).st_size != int(sys.argv[2]):
                sys.exit(1)
            print(hashlib.file_digest(stream, "sha256").hexdigest())
        """;

    /// <summary>Checks an anonymous challenge and the exact binary identity without transferring an operator token to the guest.</summary>
    internal static async Task<bool> Check(IProcessRunner observer, InventoryHost host, PaperlessService service, string container, CancellationToken token)
    {
        var receipt = service.Library.Readback;
        var id = receipt.DocumentId.ToString(CultureInfo.InvariantCulture);
        var address = host.Addresses.Single(entry => entry.NetworkId == service.Http.Network).Value;
        var route = new UriBuilder("http", address, service.Http.Port, "/api/documents/" + id + "/download/") { Query = "original=true" };
        var challenge = await ServiceGuest.Read(observer, "/usr/bin/curl", ["--noproxy", "*", "--silent", "--max-time", "8",
            "--output", "/dev/null", "--write-out", "%{http_code}", "--header", "Host: " + service.ExternalUrl.Authority, route.Uri.AbsoluteUri], token).ConfigureAwait(false);
        if (challenge.IsFailure || challenge.Value is not ("401" or "403"))
        {
            return false;
        }

        var original = await ServiceGuest.Read(observer, "/usr/bin/docker", ["exec", "--user", "paperless", container, "python3", "-c",
            Inspect, id, receipt.OriginalBytes.ToString(CultureInfo.InvariantCulture)], token).ConfigureAwait(false);
        return original.IsSuccess && original.Value == receipt.OriginalSha256;
    }
}
