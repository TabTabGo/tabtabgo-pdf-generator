using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using TabTabGo.Services.Generator.Tests.TestSupport;

namespace TabTabGo.Services.Generator.Tests;

public class GeneratorClientConstructorTests
{
    private static readonly IOptions<GeneratorOptions> ValidOptions =
        Options.Create(new GeneratorOptions { BaseUrl = TestClient.BaseUrl, ApiKey = TestClient.ApiKey });

    [Fact]
    public void Ctor_NullHttpClient_Throws()
    {
        var exception = Assert.Throws<ArgumentNullException>(
            () => new GeneratorClient(null!, ValidOptions, NullLogger<GeneratorClient>.Instance));

        Assert.Equal("httpClient", exception.ParamName);
    }

    [Fact]
    public void Ctor_NullOptions_Throws()
    {
        var exception = Assert.Throws<ArgumentNullException>(
            () => new GeneratorClient(new HttpClient(), null!, NullLogger<GeneratorClient>.Instance));

        Assert.Equal("options", exception.ParamName);
    }

    [Fact]
    public void Ctor_NullLogger_Throws()
    {
        var exception = Assert.Throws<ArgumentNullException>(
            () => new GeneratorClient(new HttpClient(), ValidOptions, null!));

        Assert.Equal("logger", exception.ParamName);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Ctor_BlankBaseUrl_ThrowsNamingTheSection(string baseUrl)
    {
        var options = Options.Create(new GeneratorOptions { BaseUrl = baseUrl, ApiKey = "key" });

        var exception = Assert.Throws<InvalidOperationException>(
            () => new GeneratorClient(new HttpClient(), options, NullLogger<GeneratorClient>.Instance));

        Assert.Contains("BaseUrl", exception.Message);
        Assert.Contains("GeneratorService", exception.Message);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Ctor_BlankApiKey_ThrowsNamingTheSection(string apiKey)
    {
        var options = Options.Create(new GeneratorOptions { BaseUrl = TestClient.BaseUrl, ApiKey = apiKey });

        var exception = Assert.Throws<InvalidOperationException>(
            () => new GeneratorClient(new HttpClient(), options, NullLogger<GeneratorClient>.Instance));

        Assert.Contains("ApiKey", exception.Message);
        Assert.Contains("GeneratorService", exception.Message);
    }

    [Fact]
    public void Ctor_ConfiguresBaseAddressHeaderTimeout()
    {
        var httpClient = new HttpClient();
        var options = Options.Create(new GeneratorOptions
        {
            BaseUrl = "https://pdf.example.com",
            ApiKey = "the-key",
            Timeout = TimeSpan.FromSeconds(7)
        });

        _ = new GeneratorClient(httpClient, options, NullLogger<GeneratorClient>.Instance);

        Assert.Equal(new Uri("https://pdf.example.com/"), httpClient.BaseAddress);
        Assert.Equal("the-key", Assert.Single(httpClient.DefaultRequestHeaders.GetValues("x-api-key")));
        Assert.Equal(TimeSpan.FromSeconds(7), httpClient.Timeout);
    }

    [Fact]
    public void Ctor_TrailingSlashes_AreNormalisedToOne()
    {
        var httpClient = new HttpClient();
        var options = Options.Create(new GeneratorOptions { BaseUrl = "https://pdf.example.com///", ApiKey = "k" });

        _ = new GeneratorClient(httpClient, options, NullLogger<GeneratorClient>.Instance);

        Assert.Equal(new Uri("https://pdf.example.com/"), httpClient.BaseAddress);
    }

    [Fact]
    public async Task BaseUrlWithPath_KeepsThePathInTheRequestUri()
    {
        var handler = RecordingHandler.ReturningPdf();
        var client = TestClient.Create(handler, baseUrl: "https://host.example.com/pdf");

        await client.GeneratePdfFromHtmlAsync("<p/>");

        Assert.Equal(new Uri("https://host.example.com/pdf/v1/documents/pdf"), handler.Single.Uri);
    }

    [Fact]
    public void Ctor_RelativeBaseUrl_Throws()
    {
        // Pinned current behaviour: a scheme-less URL fails when the client is built.
        var options = Options.Create(new GeneratorOptions { BaseUrl = "pdf.example.com", ApiKey = "k" });

        Assert.Throws<UriFormatException>(
            () => new GeneratorClient(new HttpClient(), options, NullLogger<GeneratorClient>.Instance));
    }

    [Fact]
    public void Ctor_ZeroTimeout_Throws()
    {
        // Pinned current behaviour: HttpClient rejects a non-positive timeout.
        var options = Options.Create(new GeneratorOptions
        {
            BaseUrl = TestClient.BaseUrl,
            ApiKey = "k",
            Timeout = TimeSpan.Zero
        });

        Assert.Throws<ArgumentOutOfRangeException>(
            () => new GeneratorClient(new HttpClient(), options, NullLogger<GeneratorClient>.Instance));
    }

    [Fact]
    public void Ctor_InfiniteTimeout_IsAccepted()
    {
        var httpClient = new HttpClient();
        var options = Options.Create(new GeneratorOptions
        {
            BaseUrl = TestClient.BaseUrl,
            ApiKey = "k",
            Timeout = Timeout.InfiniteTimeSpan
        });

        _ = new GeneratorClient(httpClient, options, NullLogger<GeneratorClient>.Instance);

        Assert.Equal(Timeout.InfiniteTimeSpan, httpClient.Timeout);
    }
}
