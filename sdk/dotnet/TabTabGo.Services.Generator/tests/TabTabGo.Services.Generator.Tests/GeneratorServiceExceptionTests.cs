namespace TabTabGo.Services.Generator.Tests;

public class GeneratorServiceExceptionTests
{
    [Fact]
    public void ThreeArgumentCtor_SetsMessageStatusAndBody_WithoutInnerException()
    {
        var exception = new GeneratorServiceException("failed", 502, "{\"error\":\"x\"}");

        Assert.Equal("failed", exception.Message);
        Assert.Equal(502, exception.StatusCode);
        Assert.Equal("{\"error\":\"x\"}", exception.ResponseBody);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void ThreeArgumentCtor_ResponseBodyDefaultsToNull()
    {
        var exception = new GeneratorServiceException("failed", 500);

        Assert.Null(exception.ResponseBody);
    }

    [Fact]
    public void FourArgumentCtor_KeepsTheInnerException()
    {
        var inner = new InvalidOperationException("inner");

        var exception = new GeneratorServiceException("failed", 503, "body", inner);

        Assert.Same(inner, exception.InnerException);
        Assert.Equal(503, exception.StatusCode);
        Assert.Equal("body", exception.ResponseBody);
        Assert.Equal("failed", exception.Message);
    }
}
