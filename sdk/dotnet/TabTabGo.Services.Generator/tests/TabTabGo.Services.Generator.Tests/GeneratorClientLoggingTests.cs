using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Testing;
using TabTabGo.Services.Generator.Tests.TestSupport;

namespace TabTabGo.Services.Generator.Tests;

public class GeneratorClientLoggingTests
{
    private const string SecretContent = "<html>top-secret-document-body</html>";

    [Fact]
    public async Task Response_IsDisposed_OnSuccessAndOnError()
    {
        var success = RecordingHandler.Pdf([1, 2, 3]);
        var failure = RecordingHandler.Error(HttpStatusCode.InternalServerError, "{\"error\":\"boom\"}");
        var failureContent = new TrackingContent([1]);
        failure.Content = failureContent;

        await TestClient.Create(RecordingHandler.Returning(success)).GeneratePdfFromHtmlAsync(SecretContent);
        await Assert.ThrowsAsync<GeneratorServiceException>(
            () => TestClient.Create(RecordingHandler.Returning(failure)).GeneratePdfFromHtmlAsync(SecretContent));

        Assert.True(((TrackingContent)success.Content).IsDisposed);
        Assert.True(failureContent.IsDisposed);
    }

    [Fact]
    public async Task ErrorLog_BodyTruncated_ExceptionKeepsFullBody()
    {
        var body = new string('A', 1024) + new string('Z', 100);
        var logger = new FakeLogger<GeneratorClient>();
        var client = TestClient.Create(
            RecordingHandler.Returning(RecordingHandler.Error(HttpStatusCode.UnprocessableEntity, body)), logger);

        var exception = await Assert.ThrowsAsync<GeneratorServiceException>(
            () => client.GeneratePdfFromHtmlAsync(SecretContent));

        var error = Assert.Single(logger.Collector.GetSnapshot(), r => r.Level == LogLevel.Error);
        Assert.Contains("BodyLength=1124", error.Message);
        Assert.Contains(new string('A', 1024), error.Message);
        Assert.DoesNotContain("Z", error.Message);
        Assert.Equal(body, exception.ResponseBody);
    }

    [Fact]
    public async Task ErrorLog_CarriesStatusReasonAndContentType()
    {
        var logger = new FakeLogger<GeneratorClient>();
        var client = TestClient.Create(
            RecordingHandler.Returning(RecordingHandler.Error(HttpStatusCode.BadRequest, "{}", "application/json")), logger);

        await Assert.ThrowsAsync<GeneratorServiceException>(() => client.GeneratePdfFromHtmlAsync(SecretContent));

        var error = Assert.Single(logger.Collector.GetSnapshot(), r => r.Level == LogLevel.Error);
        Assert.Contains("StatusCode=400", error.Message);
        Assert.Contains("ContentType=application/json", error.Message);
    }

    [Fact]
    public async Task SuccessLog_CarriesContentTypeAndSize()
    {
        var logger = new FakeLogger<GeneratorClient>();
        var client = TestClient.Create(RecordingHandler.ReturningPdf([1, 2, 3, 4, 5]), logger);

        await client.GeneratePdfFromDocxAsync("ZG9j");

        var messages = logger.Collector.GetSnapshot().Select(r => r.Message).ToList();
        Assert.Contains(messages, m => m.Contains("ContentType=docx"));
        Assert.Contains(messages, m => m.Contains("Size=5"));
    }

    [Fact]
    public async Task Logs_NeverContainApiKeyOrRequestContent_OnSuccess()
    {
        var logger = new FakeLogger<GeneratorClient>();
        var client = TestClient.Create(RecordingHandler.ReturningPdf(), logger);

        await client.GeneratePdfFromHtmlAsync(SecretContent);

        AssertNoSecrets(logger);
    }

    [Fact]
    public async Task Logs_NeverContainApiKeyOrRequestContent_OnServiceError()
    {
        var logger = new FakeLogger<GeneratorClient>();
        var client = TestClient.Create(
            RecordingHandler.Returning(RecordingHandler.Error(HttpStatusCode.Unauthorized, "{\"error\":\"Unauthorized\"}")),
            logger);

        var exception = await Assert.ThrowsAsync<GeneratorServiceException>(
            () => client.GeneratePdfFromHtmlAsync(SecretContent));

        AssertNoSecrets(logger);
        Assert.DoesNotContain(TestClient.ApiKey, exception.Message);
        Assert.DoesNotContain(SecretContent, exception.Message);
    }

    [Fact]
    public async Task Logs_NeverContainApiKeyOrRequestContent_OnTransportFailure()
    {
        var logger = new FakeLogger<GeneratorClient>();
        var handler = new RecordingHandler((_, _) => throw new HttpRequestException("connection refused"));
        var client = TestClient.Create(handler, logger);

        var exception = await Assert.ThrowsAsync<HttpRequestException>(
            () => client.GeneratePdfFromHtmlAsync(SecretContent));

        AssertNoSecrets(logger);
        Assert.DoesNotContain(TestClient.ApiKey, exception.Message);
        Assert.Contains(logger.Collector.GetSnapshot(), r => r.Level == LogLevel.Error && r.Exception == exception);
    }

    private static void AssertNoSecrets(FakeLogger<GeneratorClient> logger)
    {
        foreach (var record in logger.Collector.GetSnapshot())
        {
            Assert.DoesNotContain(TestClient.ApiKey, record.Message);
            Assert.DoesNotContain(SecretContent, record.Message);
            Assert.DoesNotContain(TestClient.ApiKey, record.Exception?.Message ?? string.Empty);
            Assert.DoesNotContain(SecretContent, record.Exception?.Message ?? string.Empty);
        }
    }
}
