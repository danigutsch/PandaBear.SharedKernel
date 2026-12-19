using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using SharedKernel.Processes;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Passes a web request to <c>git http-backend</c> and its answer back.</summary>
internal static class GitBackend
{
    /// <summary>Answers a request.</summary>
    internal static async Task Answer(HttpListenerContext context, string root, CancellationToken ct)
    {
        var request = context.Request;
        using var body = new MemoryStream();
        await request.InputStream.CopyToAsync(body, ct);
        var start = GitStartInfo.Create(root, ["http-backend"]);
        foreach (var (name, value) in TestGit.Environment)
        {
            start.Environment[name] = value;
        }

        start.Environment["GIT_PROJECT_ROOT"] = root;
        start.Environment["GIT_HTTP_EXPORT_ALL"] = "1";
        start.Environment["PATH_INFO"] = Uri.UnescapeDataString(request.Url!.AbsolutePath);
        start.Environment["QUERY_STRING"] = request.Url.Query.TrimStart('?');
        start.Environment["REQUEST_METHOD"] = request.HttpMethod;
        start.Environment["CONTENT_TYPE"] = request.ContentType ?? string.Empty;
        start.Environment["CONTENT_LENGTH"] = body.Length.ToString(CultureInfo.InvariantCulture);
        start.Environment["HTTP_CONTENT_ENCODING"] = request.Headers["Content-Encoding"] ?? string.Empty;
        start.Environment["GIT_PROTOCOL"] = request.Headers["Git-Protocol"] ?? string.Empty;
        start.RedirectStandardInput = true;
        var output = await new BoundedProcessRunner().Capture(start, body.ToArray(), 64 * 1024 * 1024, 1024 * 1024, ct);
        var split = output.StandardOutput.Span.IndexOf("\r\n\r\n"u8);
        Debug.Assert(split > 0, output.StandardError);
        foreach (var header in Encoding.ASCII.GetString(output.StandardOutput.Span[..split]).Split("\r\n"))
        {
            var (name, value) = header.Split(": ", 2) is [var key, var text] ? (key, text) : (header, string.Empty);
            if (name == "Status")
            {
                context.Response.StatusCode = int.Parse(value[..3], CultureInfo.InvariantCulture);
            }
            else
            {
                context.Response.Headers[name] = value;
            }
        }

        await context.Response.OutputStream.WriteAsync(output.StandardOutput[(split + 4)..], ct);
    }
}
