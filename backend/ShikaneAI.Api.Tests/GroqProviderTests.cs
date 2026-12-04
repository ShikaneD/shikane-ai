using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Services;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class GroqProviderTests
{
    [Fact]
    public void DefaultGroqModelIsThePreferredSupportedModel()
    {
        Assert.Equal("openai/gpt-oss-120b", new LlmOptions().Model);
    }

    [Fact]
    public async Task MissingModelProducesActionableConfigurationDiagnostic()
    {
        var provider = CreateProvider(
            HttpStatusCode.NotFound,
            """{"error":{"message":"The requested model does not exist or is unavailable.","type":"invalid_request_error","code":"model_not_found"}}""");

        var exception = await Assert.ThrowsAsync<LlmException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync([], CancellationToken.None)) { }
        });

        Assert.Contains("openai/gpt-oss-120b", exception.Message);
        Assert.Contains("Llm:Model", exception.Message);
        Assert.DoesNotContain("secret-test-key", exception.Message);
    }

    [Fact]
    public async Task ProviderErrorDoesNotExposeConfiguredApiKey()
    {
        var provider = CreateProvider(
            HttpStatusCode.Unauthorized,
            """{"error":{"message":"Rejected Bearer secret-test-key"}}""");

        var exception = await Assert.ThrowsAsync<LlmException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync([], CancellationToken.None)) { }
        });

        Assert.Contains("rejected the configured API key", exception.Message);
        Assert.DoesNotContain("secret-test-key", exception.Message);
    }

    [Fact]
    public async Task VisionModelFailureIdentifiesTheVisionModel()
    {
        var provider = CreateProvider(
            HttpStatusCode.NotFound,
            """{"error":{"code":"model_not_found","message":"Model unavailable"}}""");

        var exception = await Assert.ThrowsAsync<LlmException>(async () =>
        {
            await foreach (var _ in provider.StreamAsync(
                [new ChatTurn("user", "Describe this.", "data:image/png;base64,AA==")],
                CancellationToken.None)) { }
        });

        Assert.Contains("qwen/qwen3.8-27b", exception.Message);
        Assert.DoesNotContain("openai/gpt-oss-120b", exception.Message);
    }

    private static GroqProvider CreateProvider(HttpStatusCode status, string body)
    {
        var handler = new StaticResponseHandler(status, body);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.groq.test/v1/") };
        return new GroqProvider(http, Options.Create(new LlmOptions
        {
            ApiKey = "secret-test-key",
            Model = "openai/gpt-oss-120b",
            VisionModel = "qwen/qwen3.8-27b"
        }));
    }

    private sealed class StaticResponseHandler(HttpStatusCode status, string body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json")
            });
    }
}
