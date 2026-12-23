using System.Net;
using System.Text.Json;
using TabTabGo.Services.Generator.Models;
using TabTabGo.Services.Generator.Tests.TestSupport;

namespace TabTabGo.Services.Generator.Tests;

public class GeneratorClientMethodTests
{
    // The four public methods, called by key so every behaviour is asserted on each of them.
    private static Task<byte[]> Invoke(
        GeneratorClient client,
        string method,
        string? content,
        PdfOptions? options = null,
        CancellationToken cancellationToken = default) => method switch
    {
        "html" => client.GeneratePdfFromHtmlAsync(content!, options, cancellationToken),
        "docx" => client.GeneratePdfFromDocxAsync(content!, options, cancellationToken),
        "word-xml" => client.GeneratePdfFromWordXmlAsync(content!, options, cancellationToken),
        "generic" => client.GeneratePdfAsync("html", content!, options, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(method))
    };

    private static string WireContentType(string method) => method == "generic" ? "html" : method;

    [Theory]
    [InlineData("html")]
    [InlineData("docx")]
    [InlineData("word-xml")]
    [InlineData("generic")]
    public async Task Method_Success_ReturnsBytesAndPostsToTheEndpoint(string method)
    {
        var pdf = new byte[] { 0x25, 0x50, 0x44, 0x46, 0x2D };
        var handler = RecordingHandler.ReturningPdf(pdf);
        var client = TestClient.Create(handler);

        var result = await Invoke(client, method, "payload");

        Assert.Equal(pdf, result);
        Assert.Equal(HttpMethod.Post, handler.Single.Method);
        Assert.Equal(new Uri("https://pdf.example.com/v1/documents/pdf"), handler.Single.Uri);
    }

    [Theory]
    [InlineData("html")]
    [InlineData("docx")]
    [InlineData("word-xml")]
    [InlineData("generic")]
    public async Task Method_SendsWireContentTypeContentAndApiKey(string method)
    {
        var handler = RecordingHandler.ReturningPdf();
        var client = TestClient.Create(handler);

        await Invoke(client, method, "payload-value");

        using var json = JsonDocument.Parse(handler.Single.Body!);
        Assert.Equal(WireContentType(method), json.RootElement.GetProperty("contentType").GetString());
        Assert.Equal("payload-value", json.RootElement.GetProperty("content").GetString());
        Assert.Equal(TestClient.ApiKey, Assert.Single(handler.Single.Headers["x-api-key"]));
    }

    [Fact]
    public async Task GeneratePdfAsync_UnknownContentType_IsSentAsGiven()
    {
        var handler = RecordingHandler.ReturningPdf();
        var client = TestClient.Create(handler);

        await client.GeneratePdfAsync("custom-type", "some content");

        using var json = JsonDocument.Parse(handler.Single.Body!);
        Assert.Equal("custom-type", json.RootElement.GetProperty("contentType").GetString());
    }

    [Theory]
    [InlineData("html")]
    [InlineData("docx")]
    [InlineData("word-xml")]
    [InlineData("generic")]
    public async Task Method_NullContent_ThrowsArgumentNullException(string method)
    {
        var client = TestClient.Create(RecordingHandler.ReturningPdf());

        await Assert.ThrowsAsync<ArgumentNullException>(() => Invoke(client, method, null));
    }

    [Theory]
    [InlineData("html", "")]
    [InlineData("docx", "")]
    [InlineData("word-xml", "")]
    [InlineData("generic", "")]
    [InlineData("html", "   ")]
    [InlineData("docx", "   ")]
    [InlineData("word-xml", "   ")]
    [InlineData("generic", "   ")]
    public async Task Method_BlankContent_ThrowsArgumentExceptionAndSendsNothing(string method, string content)
    {
        var handler = RecordingHandler.ReturningPdf();
        var client = TestClient.Create(handler);

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => Invoke(client, method, content));

        Assert.IsNotType<ArgumentNullException>(exception);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public async Task GeneratePdfAsync_BlankContentType_ThrowsArgumentException(string contentType)
    {
        var handler = RecordingHandler.ReturningPdf();
        var client = TestClient.Create(handler);

        await Assert.ThrowsAsync<ArgumentException>(() => client.GeneratePdfAsync(contentType, "content"));

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData("html", 400, "Bad Request")]
    [InlineData("docx", 401, "Unauthorized")]
    [InlineData("word-xml", 403, "Forbidden")]
    [InlineData("generic", 422, "Unprocessable Entity")]
    [InlineData("html", 500, "Internal Server Error")]
    [InlineData("docx", 503, "Service Unavailable")]
    [InlineData("word-xml", 504, "Gateway Timeout")]
    public async Task Method_NonSuccess_ThrowsGeneratorServiceException(string method, int status, string reason)
    {
        var body = "{\"error\":\"" + reason + "\"}";
        var client = TestClient.Create(
            RecordingHandler.Returning(RecordingHandler.Error((HttpStatusCode)status, body)));

        var exception = await Assert.ThrowsAsync<GeneratorServiceException>(() => Invoke(client, method, "payload"));

        Assert.Equal(status, exception.StatusCode);
        Assert.Equal(body, exception.ResponseBody);
        Assert.Contains(status.ToString(), exception.Message);
    }

    [Fact]
    public async Task NonSuccess_MessageHasStatus()
    {
        // Pinned current behaviour: with an empty reason phrase the message ends "returned 401 .".
        var response = RecordingHandler.Error(HttpStatusCode.Unauthorized, "{}");
        response.ReasonPhrase = string.Empty;
        var client = TestClient.Create(RecordingHandler.Returning(response));

        var exception = await Assert.ThrowsAsync<GeneratorServiceException>(
            () => client.GeneratePdfFromHtmlAsync("<p/>"));

        Assert.Equal("PDF generator service returned 401 .", exception.Message);
    }

    [Fact]
    public async Task Success_ReturnsBodyAsIs()
    {
        // Pinned current behaviour: a 200 that is not a PDF is returned unchanged.
        var json = "{\"not\":\"a pdf\"}"u8.ToArray();
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(json) };
        var client = TestClient.Create(RecordingHandler.Returning(response));

        var result = await client.GeneratePdfFromHtmlAsync("<p/>");

        Assert.Equal(json, result);
    }

    [Fact]
    public async Task TransportFailure_Propagates()
    {
        var handler = new RecordingHandler((_, _) => throw new HttpRequestException("connection refused"));
        var client = TestClient.Create(handler);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(() => client.GeneratePdfFromHtmlAsync("<p/>"));

        Assert.Equal("connection refused", exception.Message);
    }

    [Fact]
    public async Task CallerCancellation_Propagates()
    {
        // Pinned current behaviour: the caller's own cancellation surfaces as an OperationCanceledException.
        using var cts = new CancellationTokenSource();
        var handler = new RecordingHandler(async (_, ct) =>
        {
            await cts.CancelAsync();
            ct.ThrowIfCancellationRequested();
            return RecordingHandler.Pdf([1]);
        });
        var client = TestClient.Create(handler);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.GeneratePdfFromHtmlAsync("<p/>", cancellationToken: cts.Token));
    }

    [Fact]
    public async Task HttpClientTimeout_SurfacesAsTaskCanceledException()
    {
        var handler = new RecordingHandler(async (_, ct) =>
        {
            await Task.Delay(Timeout.Infinite, ct);
            return RecordingHandler.Pdf([1]);
        });
        var client = TestClient.Create(handler, timeout: TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAsync<TaskCanceledException>(() => client.GeneratePdfFromHtmlAsync("<p/>"));
    }

    [Fact]
    public async Task ConcurrentCalls_ReturnIndependentResultsWithOneApiKeyHeader()
    {
        var handler = new RecordingHandler(async (request, _) =>
        {
            var body = await request.Content!.ReadAsStringAsync();
            return RecordingHandler.Pdf(System.Text.Encoding.UTF8.GetBytes(body.Contains("one") ? "ONE" : "TWO"));
        });
        var client = TestClient.Create(handler);

        var results = await Task.WhenAll(
            client.GeneratePdfFromHtmlAsync("one"),
            client.GeneratePdfFromHtmlAsync("two"));

        Assert.Equal("ONE", System.Text.Encoding.UTF8.GetString(results[0]));
        Assert.Equal("TWO", System.Text.Encoding.UTF8.GetString(results[1]));
        Assert.All(handler.Requests, r => Assert.Single(r.Headers["x-api-key"]));
    }
}
