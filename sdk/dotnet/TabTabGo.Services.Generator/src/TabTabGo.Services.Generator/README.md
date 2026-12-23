# TabTabGo.Services.Generator

A strongly-typed .NET client for the [TabTabGo PDF Generator](https://github.com/TabTabGo/tabtabgo-pdf-generator) service.

Instead of writing raw `HttpClient` calls, handling API-key headers, serialization and logging yourself, this package gives you one injectable client that converts HTML, DOCX and Word XML to PDF.

## Installation

```bash
dotnet add package TabTabGo.Services.Generator
```

The package major version is the .NET major version it targets:

| Your project targets | Package version |
|---|---|
| .NET 8 | `8.x` |
| .NET 10 | `10.x` |
| .NET 11 | `11.x` |

This is the `8.x` line (`net8.0`).

## Configuration

### appsettings.json

```json
{
  "GeneratorService": {
    "BaseUrl": "https://your-pdf-generator-host",
    "ApiKey": "your-api-key",
    "Timeout": "00:00:30"
  }
}
```

Keep the API key in your host's secret store (user secrets, a key vault, an environment variable), not in a file that is committed.

| Option | Default | Description |
|---|---|---|
| `BaseUrl` | none, required | Base URL of the service, for example `https://pdf.example.com`. A path is kept: `https://host/pdf` posts to `https://host/pdf/v1/documents/pdf`. |
| `ApiKey` | none, required | Sent as the `x-api-key` request header. |
| `Timeout` | 30 seconds | HTTP request timeout. |

A missing `BaseUrl` or `ApiKey` throws an `InvalidOperationException` when the client is created.

### Program.cs / Startup.cs

Both registrations add `IGeneratorClient` as a typed `HttpClient` through `IHttpClientFactory`.

```csharp
// Bind from a configuration section (recommended)
builder.Services.AddGeneratorClient(
    builder.Configuration.GetSection(GeneratorOptions.SectionName));

// Or configure in code
builder.Services.AddGeneratorClient(opts =>
{
    opts.BaseUrl = "https://your-pdf-generator-host";
    opts.ApiKey  = "your-api-key";
});
```

## Usage

Inject `IGeneratorClient` wherever you need it:

```csharp
public class MyService
{
    private readonly IGeneratorClient _generator;

    public MyService(IGeneratorClient generator)
    {
        _generator = generator;
    }

    // HTML to PDF
    public async Task<byte[]> HtmlToPdfAsync(string html)
    {
        return await _generator.GeneratePdfFromHtmlAsync(html, new PdfOptions
        {
            Format = "A4",
            PrintBackground = true,
            Margin = new PdfMargin { Top = "1cm", Bottom = "1cm", Left = "1cm", Right = "1cm" }
        });
    }

    // DOCX to PDF (pass the file as base64)
    public async Task<byte[]> DocxToPdfAsync(byte[] docxBytes)
    {
        var base64 = Convert.ToBase64String(docxBytes);
        return await _generator.GeneratePdfFromDocxAsync(base64);
    }

    // Word XML to PDF
    public async Task<byte[]> WordXmlToPdfAsync(string wordXml)
    {
        return await _generator.GeneratePdfFromWordXmlAsync(wordXml);
    }
}
```

| Method | Content |
|---|---|
| `GeneratePdfFromHtmlAsync(html, options?, ct)` | an HTML string |
| `GeneratePdfFromDocxAsync(docxBase64, options?, ct)` | a DOCX file, base64-encoded |
| `GeneratePdfFromWordXmlAsync(wordXml, options?, ct)` | a Word XML string |
| `GeneratePdfAsync(contentType, content, options?, ct)` | the content type as the service names it: `"html"`, `"docx"` or `"word-xml"` |

Every method makes exactly one HTTP call and returns the PDF bytes. The client does not retry; add resilience (retries, circuit breaker) to the `HttpClient` through the `IHttpClientBuilder` of your host if you need it. A null content argument throws `ArgumentNullException` and an empty or whitespace one `ArgumentException`, before any request is sent.

The whole response is read into memory as a `byte[]`.

## PDF Options

All `PdfOptions` properties are optional; a property you leave `null` is not sent.

| Property | Type | Description |
|---|---|---|
| `Format` | `string?` | Paper format: `"A4"`, `"Letter"`, etc. |
| `Width` | `string?` | Paper width, e.g. `"210mm"` |
| `Height` | `string?` | Paper height, e.g. `"297mm"` |
| `PrintBackground` | `bool?` | Include background graphics |
| `Landscape` | `bool?` | Landscape orientation |
| `PageRanges` | `string?` | Page ranges, e.g. `"1-5, 8"` |
| `PreferCssPageSize` | `bool?` | Use CSS-defined page size |
| `DisplayHeaderFooter` | `bool?` | Show header/footer |
| `HeaderTemplate` | `string?` | HTML header template |
| `FooterTemplate` | `string?` | HTML footer template |
| `Margin` | `PdfMargin?` | Page margins (`Top`, `Right`, `Bottom`, `Left`) |

## Error Handling

If the service returns a non-success HTTP response, a `GeneratorServiceException` is thrown. It carries the HTTP status code and the full response body:

```csharp
try
{
    var pdf = await _generator.GeneratePdfFromHtmlAsync(html);
}
catch (GeneratorServiceException ex)
{
    Console.WriteLine($"Service error {ex.StatusCode}: {ex.ResponseBody}");
}
```

Transport failures (`HttpRequestException`) propagate unchanged. A response with a success status is returned as it is: the client does not check that the bytes are a PDF.

## Timeout and cancellation

The `Timeout` option is applied to the underlying `HttpClient`; when it elapses the call throws a `TaskCanceledException`. Pass a `CancellationToken` to cancel a call yourself; the cancellation surfaces as an `OperationCanceledException`.

## Logging

The client logs through `ILogger<GeneratorClient>`:

- `Debug`: the content type of a request, and the size of the PDF returned by a successful call.
- `Error`: a failed call, with the HTTP status, reason, response content type, response body length and the first 1,024 characters of the response body.

The API key, the document you send and the PDF you receive are never logged.

## `HttpClient` lifetime

The client configures the `HttpClient` it is given (base address, `x-api-key` header, timeout) when it is created. Use the registration methods above, which create a new `HttpClient` for every client instance. Do not construct `GeneratorClient` yourself over an `HttpClient` you reuse elsewhere: a client that has already sent a request cannot have its base address changed, and a second client over the same instance would add the header twice.

## Versioning

The package version follows the .NET version it targets (`8.x`, `10.x`, `11.x`). Going from `1.0.0` to `8.0.0` is a change of version scheme, not of API: the public API is the same, and the later lines only add support for newer .NET versions. Patch releases do not change the public API.

### What changed in 8.0.0

- The package is released as `8.0.0`, the `net8.0` line, and is licensed under MIT (it was ISC).
- The package carries the TabTabGo icon, a README, the repository URL and symbols (`.snupkg`).
- The package now declares `Microsoft.Extensions.Options.ConfigurationExtensions` and `Microsoft.Extensions.Configuration.Abstractions`, which the registration methods already used through other packages.
- The error log no longer prints an unbounded response body (see Logging); the exception still carries the full body.
- The HTTP response is disposed after every call.

## License

This SDK (the `sdk/dotnet/TabTabGo.Services.Generator` folder of the repository) is licensed under the MIT license; the rest of the repository is licensed as stated in its root files.
