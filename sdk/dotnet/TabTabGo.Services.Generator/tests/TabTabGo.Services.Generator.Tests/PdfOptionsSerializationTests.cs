using System.Text.Json;
using TabTabGo.Services.Generator.Models;
using TabTabGo.Services.Generator.Tests.TestSupport;

namespace TabTabGo.Services.Generator.Tests;

public class PdfOptionsSerializationTests
{
    private static async Task<JsonElement> SendAndReadRequestAsync(PdfOptions? options)
    {
        var handler = RecordingHandler.ReturningPdf();
        await TestClient.Create(handler).GeneratePdfFromHtmlAsync("<p/>", options);
        return JsonDocument.Parse(handler.Single.Body!).RootElement.Clone();
    }

    [Fact]
    public async Task NullOptions_AreNotSent()
    {
        var root = await SendAndReadRequestAsync(null);

        Assert.False(root.TryGetProperty("options", out _));
    }

    [Fact]
    public async Task AllNullOptions_AreSentAsEmptyObject()
    {
        var root = await SendAndReadRequestAsync(new PdfOptions());

        Assert.Equal("{}", root.GetProperty("options").GetRawText());
    }

    [Fact]
    public async Task EveryOption_IsSentWithTheServiceWireName()
    {
        var options = new PdfOptions
        {
            Format = "A4",
            Width = "210mm",
            Height = "297mm",
            PrintBackground = true,
            Landscape = false,
            PageRanges = "1-2",
            PreferCssPageSize = true,
            DisplayHeaderFooter = true,
            HeaderTemplate = "<h/>",
            FooterTemplate = "<f/>",
            Margin = new PdfMargin { Top = "1cm", Right = "2cm", Bottom = "3cm", Left = "4cm" }
        };

        var sent = (await SendAndReadRequestAsync(options)).GetProperty("options");

        Assert.Equal("A4", sent.GetProperty("format").GetString());
        Assert.Equal("210mm", sent.GetProperty("width").GetString());
        Assert.Equal("297mm", sent.GetProperty("height").GetString());
        Assert.True(sent.GetProperty("printBackground").GetBoolean());
        Assert.False(sent.GetProperty("landscape").GetBoolean());
        Assert.Equal("1-2", sent.GetProperty("pageRanges").GetString());
        Assert.True(sent.GetProperty("preferCSSPageSize").GetBoolean());
        Assert.True(sent.GetProperty("displayHeaderFooter").GetBoolean());
        Assert.Equal("<h/>", sent.GetProperty("headerTemplate").GetString());
        Assert.Equal("<f/>", sent.GetProperty("footerTemplate").GetString());
        var margin = sent.GetProperty("margin");
        Assert.Equal("1cm", margin.GetProperty("top").GetString());
        Assert.Equal("2cm", margin.GetProperty("right").GetString());
        Assert.Equal("3cm", margin.GetProperty("bottom").GetString());
        Assert.Equal("4cm", margin.GetProperty("left").GetString());
        Assert.Equal(11, sent.EnumerateObject().Count());
    }

    [Fact]
    public async Task NullProperties_AreOmitted()
    {
        var sent = (await SendAndReadRequestAsync(new PdfOptions { Format = "Letter" })).GetProperty("options");

        Assert.Equal("{\"format\":\"Letter\"}", sent.GetRawText());
    }

    [Fact]
    public async Task PartialMargin_OmitsTheUnsetSides()
    {
        var sent = (await SendAndReadRequestAsync(new PdfOptions { Margin = new PdfMargin { Top = "1cm" } }))
            .GetProperty("options");

        Assert.Equal("{\"margin\":{\"top\":\"1cm\"}}", sent.GetRawText());
    }

    [Fact]
    public void PdfOptions_DefaultsAreAllNull()
    {
        var options = new PdfOptions();

        Assert.Null(options.Format);
        Assert.Null(options.Width);
        Assert.Null(options.Height);
        Assert.Null(options.PrintBackground);
        Assert.Null(options.Landscape);
        Assert.Null(options.PageRanges);
        Assert.Null(options.PreferCssPageSize);
        Assert.Null(options.DisplayHeaderFooter);
        Assert.Null(options.HeaderTemplate);
        Assert.Null(options.FooterTemplate);
        Assert.Null(options.Margin);
    }

    [Fact]
    public void PdfMargin_DefaultsAreAllNull()
    {
        var margin = new PdfMargin();

        Assert.Null(margin.Top);
        Assert.Null(margin.Right);
        Assert.Null(margin.Bottom);
        Assert.Null(margin.Left);
    }

    [Fact]
    public void ContentType_ValuesArePinned()
    {
        Assert.Equal(0, (int)ContentType.Html);
        Assert.Equal(1, (int)ContentType.Docx);
        Assert.Equal(2, (int)ContentType.WordXml);
        Assert.Equal(3, Enum.GetValues<ContentType>().Length);
    }
}
