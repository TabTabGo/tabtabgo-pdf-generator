using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace TabTabGo.Services.Generator.Tests.TestSupport;

/// <summary>Builds a <see cref="GeneratorClient"/> on a handler with the values the tests assert on.</summary>
internal static class TestClient
{
    public const string BaseUrl = "https://pdf.example.com/";
    public const string ApiKey = "test-api-key";

    public static GeneratorClient Create(
        HttpMessageHandler handler,
        ILogger<GeneratorClient>? logger = null,
        string baseUrl = BaseUrl,
        TimeSpan? timeout = null)
    {
        var options = new GeneratorOptions { BaseUrl = baseUrl, ApiKey = ApiKey };
        if (timeout is not null)
        {
            options.Timeout = timeout.Value;
        }

        return new GeneratorClient(
            new HttpClient(handler),
            Options.Create(options),
            logger ?? NullLogger<GeneratorClient>.Instance);
    }
}
