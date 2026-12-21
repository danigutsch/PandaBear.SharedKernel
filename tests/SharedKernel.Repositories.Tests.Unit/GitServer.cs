using System.Net;
using System.Text;

namespace SharedKernel.Repositories.Tests.Unit;

/// <summary>Serves a bare repository with <c>git http-backend</c> on this machine, as a forge does, and records what clients send.</summary>
internal sealed class GitServer : IAsyncDisposable
{
    private readonly HttpListener _listener = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly TemporaryDirectory _directory = new();
    private readonly Task _loop;
    private readonly string? _authorization;

    private GitServer(int port, string? token)
    {
        _authorization = token is null ? null : "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("x-access-token:" + token));
        Address = new Uri(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://localhost:{port}/owner/name.git"));
        _listener.Prefixes.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"http://localhost:{port}/"));
        _listener.Start();
        _loop = Serve();
    }

    /// <summary>Gets the address of the repository.</summary>
    public Uri Address { get; }

    /// <summary>Gets the bare repository.</summary>
    public string Repository => Path.Join(_directory.Path, "owner", "name.git");

    /// <summary>Gets the authorization headers that arrived.</summary>
    public List<string?> Authorizations { get; } = [];

    /// <summary>Gets or sets where every request is sent instead.</summary>
    public Uri? RedirectTo { get; set; }

    /// <summary>Starts a server with one commit on the branch <c>trunk</c>.</summary>
    public static async Task<GitServer> Start(string? token, CancellationToken ct, params (string Path, string Text)[] files)
    {
        var server = new GitServer(FreePort(), token);
        Directory.CreateDirectory(server.Repository);
        await TestGit.Run(server.Repository, ["init", "--quiet", "--bare", "--initial-branch=trunk"], ct);
        await TestGit.Run(server.Repository, ["config", "http.receivepack", "true"], ct);
        await server.Add(ct, files);
        return server;
    }

    /// <summary>Adds a commit to <c>trunk</c>.</summary>
    public async Task<string> Add(CancellationToken ct, params (string Path, string Text)[] files)
    {
        using var source = new TemporaryDirectory();
        await TestGit.Run(source.Path, ["init", "--quiet", "--initial-branch=trunk"], ct);
        var trunk = await TestGit.TryRun(Repository, ["rev-parse", "--verify", "--quiet", "trunk"], ct);
        if (trunk.ExitCode == 0)
        {
            await TestGit.Run(source.Path, ["pull", "--quiet", Repository, "trunk"], ct);
        }

        foreach (var (path, text) in files)
        {
            source.Write(path, text);
        }

        var commit = await TestGit.CommitAll(source.Path, ct);
        await TestGit.Run(source.Path, ["push", "--quiet", Repository, "HEAD:refs/heads/trunk"], ct);
        return commit.Trim();
    }

    /// <summary>Adds a commit with a submodule in the directory <c>inner</c>.</summary>
    public async Task AddSubmodule(CancellationToken ct)
    {
        using var source = new TemporaryDirectory();
        await TestGit.Run(source.Path, ["clone", "--quiet", Repository, "."], ct);
        await TestGit.Run(source.Path, ["update-index", "--add", "--cacheinfo", "160000,1111111111111111111111111111111111111111,inner"], ct);
        await TestGit.Run(source.Path, ["-c", "user.name=a", "-c", "user.email=a@example.invalid", "commit", "--quiet", "-m", "submodule"], ct);
        await TestGit.Run(source.Path, ["push", "--quiet", Repository, "HEAD:refs/heads/trunk"], ct);
    }

    /// <summary>Makes the server refuse every push.</summary>
    /// <param name="text">What it tells the client.</param>
    public void Refuse(string text)
    {
        var hook = Path.Join(Repository, "hooks", "pre-receive");
        Directory.CreateDirectory(Path.GetDirectoryName(hook)!);
        File.WriteAllText(hook, $"#!/bin/sh\necho '{text}' >&2\nexit 1\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(hook, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();
        _listener.Close();
        await _loop;
        _stop.Dispose();
        _directory.Dispose();
    }

    private static int FreePort()
    {
        using var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        return ((IPEndPoint)probe.LocalEndpoint).Port;
    }

    private async Task Serve()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var context = await _listener.GetContextAsync();
                await Answer(context);
            }
            catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException)
            {
                return;
            }
        }
    }

    private async Task Answer(HttpListenerContext context)
    {
        var request = context.Request;
        var authorization = request.Headers["Authorization"];
        Authorizations.Add(authorization);
        if (RedirectTo is { } target)
        {
            context.Response.StatusCode = 302;
            context.Response.RedirectLocation = new Uri(target, request.RawUrl!.Replace("/owner/name.git", target.AbsolutePath, StringComparison.Ordinal)).ToString();
        }
        else if (_authorization is not null && authorization != _authorization)
        {
            context.Response.StatusCode = 401;
            context.Response.AddHeader("WWW-Authenticate", "Basic realm=\"git\"");
        }
        else
        {
            await GitBackend.Answer(context, _directory.Path, _stop.Token);
        }

        context.Response.Close();
    }
}
