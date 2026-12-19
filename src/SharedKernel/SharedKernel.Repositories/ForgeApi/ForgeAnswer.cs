using System.Net;
using System.Net.Http.Headers;

namespace SharedKernel.Repositories;

/// <summary>The answer of a forge to a request it accepted.</summary>
/// <param name="Status">The status: the expected or the handled one.</param>
/// <param name="Content">The content.</param>
/// <param name="Headers">The headers.</param>
internal sealed record ForgeAnswer(HttpStatusCode Status, byte[] Content, HttpResponseHeaders Headers);
