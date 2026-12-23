using System.Text;
using Microsoft.Extensions.Configuration;

namespace TabTabGo.Services.Generator.Tests;

public class GeneratorOptionsTests
{
    [Fact]
    public void Defaults_AreEmptyStringsAndThirtySeconds()
    {
        var options = new GeneratorOptions();

        Assert.Equal(string.Empty, options.BaseUrl);
        Assert.Equal(string.Empty, options.ApiKey);
        Assert.Equal(TimeSpan.FromSeconds(30), options.Timeout);
    }

    [Fact]
    public void SectionName_IsGeneratorService()
    {
        Assert.Equal("GeneratorService", GeneratorOptions.SectionName);
    }

    [Fact]
    public void Properties_AreSettable()
    {
        var options = new GeneratorOptions
        {
            BaseUrl = "https://x.example.com",
            ApiKey = "k",
            Timeout = TimeSpan.FromMinutes(2)
        };

        Assert.Equal("https://x.example.com", options.BaseUrl);
        Assert.Equal("k", options.ApiKey);
        Assert.Equal(TimeSpan.FromMinutes(2), options.Timeout);
    }

    [Fact]
    public void BindsFromAConfigurationSection_IncludingTimeout()
    {
        const string json = """
            { "GeneratorService": { "BaseUrl": "https://pdf.example.com", "ApiKey": "secret", "Timeout": "00:01:00" } }
            """;
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();

        var options = configuration.GetSection(GeneratorOptions.SectionName).Get<GeneratorOptions>();

        Assert.NotNull(options);
        Assert.Equal("https://pdf.example.com", options.BaseUrl);
        Assert.Equal("secret", options.ApiKey);
        Assert.Equal(TimeSpan.FromMinutes(1), options.Timeout);
    }
}
