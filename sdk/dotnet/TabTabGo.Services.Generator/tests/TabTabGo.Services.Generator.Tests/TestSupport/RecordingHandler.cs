using System.Collections.Concurrent;
using System.Net;

namespace TabTabGo.Services.Generator.Tests.TestSupport;

/// <summary>A request as the handler saw it (the body is read before the response is produced).</summary>
internal sealed record RecordedRequest(
    HttpMethod Method,
    Uri? Uri,
    IReadOnlyDictionary<string, string[]> Headers,
    string? Body);

/// <summary>A response content that remembers whether it was disposed.</summary>
internal sealed class TrackingContent(byte[] bytes) : ByteArrayContent(bytes)
{
    public bool IsDisposed { get; private set; }

    protected override void Dispose(bool disposing)
    {
        IsDisposed = true;
        base.Dispose(disposing);
    }
}

/// <summary>An <see cref="HttpMessageHandler"/> that records every request and answers through a delegate.</summary>
internal sealed class RecordingHandler(
    Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
{
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    public IReadOnlyCollection<RecordedRequest> Requests => _requests;

    public RecordedRequest Single => Assert.Single(_requests);

    public static RecordingHandler Returning(HttpResponseMessage response) =>
        new((_, _) => Task.FromResult(response));

    public static RecordingHandler ReturningPdf(byte[]? bytes = null) =>
        new((_, _) => Task.FromResult(Pdf(bytes ?? [0x25, 0x50, 0x44, 0x46])));

    public static HttpResponseMessage Pdf(byte[] bytes)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new TrackingContent(bytes) };
        response.Content.Headers.ContentType = new("application/pdf");
        return response;
    }

    public static HttpResponseMessage Error(HttpStatusCode status, string body, string mediaType = "application/json")
    {
        var response = new HttpResponseMessage(status) { Content = new StringContent(body) };
        response.Content.Headers.ContentType = new(mediaType);
        return response;
    }

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
        var headers = request.Headers.ToDictionary(h => h.Key, h => h.Value.ToArray());
        _requests.Enqueue(new RecordedRequest(request.Method, request.RequestUri, headers, body));

        return await respond(request, cancellationToken);
    }
}
