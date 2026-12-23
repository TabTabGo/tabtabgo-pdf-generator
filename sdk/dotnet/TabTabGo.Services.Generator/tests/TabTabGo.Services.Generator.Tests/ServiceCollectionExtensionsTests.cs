using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TabTabGo.Services.Generator.Tests.TestSupport;

namespace TabTabGo.Services.Generator.Tests;

public class ServiceCollectionExtensionsTests
{
    private static ServiceProvider BuildProvider(IServiceCollection services, RecordingHandler handler)
    {
        // Replaces the primary handler of every HttpClient so the request stays in memory.
        services.ConfigureHttpClientDefaults(builder => builder.ConfigurePrimaryHttpMessageHandler(() => handler));
        return services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
    }

    [Fact]
    public async Task AddGeneratorClient_Action_ResolvesTheClientWithTheConfiguredValues()
    {
        var handler = RecordingHandler.ReturningPdf([9, 9]);
        var services = new ServiceCollection();

        services.AddGeneratorClient(options =>
        {
            options.BaseUrl = "https://configured.example.com";
            options.ApiKey = "configured-key";
        });
        await using var provider = BuildProvider(services, handler);

        var client = provider.GetRequiredService<IGeneratorClient>();
        var result = await client.GeneratePdfFromHtmlAsync("<p/>");

        Assert.IsType<GeneratorClient>(client);
        Assert.Equal([9, 9], result);
        Assert.Equal(new Uri("https://configured.example.com/v1/documents/pdf"), handler.Single.Uri);
        Assert.Equal("configured-key", Assert.Single(handler.Single.Headers["x-api-key"]));
    }

    [Fact]
    public void AddGeneratorClient_Action_ReturnsTheSameCollection()
    {
        var services = new ServiceCollection();

        var returned = services.AddGeneratorClient(_ => { });

        Assert.Same(services, returned);
    }

    [Fact]
    public void AddGeneratorClient_Action_NullConfigure_Throws()
    {
        var exception = Assert.Throws<ArgumentNullException>(
            () => new ServiceCollection().AddGeneratorClient((Action<GeneratorOptions>)null!));

        Assert.Equal("configure", exception.ParamName);
    }

    [Fact]
    public void AddGeneratorClient_Action_NullServices_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => ServiceCollectionExtensions.AddGeneratorClient(null!, _ => { }));
    }

    [Fact]
    public async Task AddGeneratorClient_Configuration_BindsTheSection()
    {
        const string json = """
            { "GeneratorService": { "BaseUrl": "https://bound.example.com", "ApiKey": "bound-key", "Timeout": "00:00:10" } }
            """;
        var configuration = new ConfigurationBuilder()
            .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
            .Build();
        var handler = RecordingHandler.ReturningPdf();
        var services = new ServiceCollection();

        services.AddGeneratorClient(configuration.GetSection(GeneratorOptions.SectionName));
        await using var provider = BuildProvider(services, handler);

        var client = provider.GetRequiredService<IGeneratorClient>();
        await client.GeneratePdfFromHtmlAsync("<p/>");

        Assert.Equal(new Uri("https://bound.example.com/v1/documents/pdf"), handler.Single.Uri);
        Assert.Equal("bound-key", Assert.Single(handler.Single.Headers["x-api-key"]));
    }

    [Fact]
    public void AddGeneratorClient_Configuration_ReturnsTheSameCollection()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        var returned = services.AddGeneratorClient(configuration);

        Assert.Same(services, returned);
    }

    [Fact]
    public void AddGeneratorClient_Configuration_NullConfiguration_Throws()
    {
        var exception = Assert.Throws<ArgumentNullException>(
            () => new ServiceCollection().AddGeneratorClient((IConfiguration)null!));

        Assert.Equal("configuration", exception.ParamName);
    }

    [Fact]
    public void AddGeneratorClient_Configuration_NullServices_Throws()
    {
        Assert.Throws<ArgumentNullException>(
            () => ServiceCollectionExtensions.AddGeneratorClient(null!, new ConfigurationBuilder().Build()));
    }
}
