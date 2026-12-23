using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Services.Generator.Models;

namespace TabTabGo.Services.Generator.Tests;

/// <summary>The registration and usage snippets of the package README, so a change that breaks them breaks the build.</summary>
public class ReadmeSnippetsTests
{
    [Fact]
    public void ReadmeRegistrationSnippets_Compile_AndRegisterTheClient()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["GeneratorService:BaseUrl"] = "https://your-pdf-generator-host",
                ["GeneratorService:ApiKey"] = "your-api-key"
            })
            .Build();

        services.AddGeneratorClient(configuration.GetSection(GeneratorOptions.SectionName));
        services.AddGeneratorClient(opts =>
        {
            opts.BaseUrl = "https://your-pdf-generator-host";
            opts.ApiKey = "your-api-key";
        });

        Assert.Contains(services, d => d.ServiceType == typeof(IGeneratorClient));
    }

    [Fact]
    public void ReadmeUsageSnippet_OptionsCompile()
    {
        var options = new PdfOptions
        {
            Format = "A4",
            PrintBackground = true,
            Margin = new PdfMargin { Top = "1cm", Bottom = "1cm", Left = "1cm", Right = "1cm" }
        };

        Assert.Equal("A4", options.Format);
    }
}
