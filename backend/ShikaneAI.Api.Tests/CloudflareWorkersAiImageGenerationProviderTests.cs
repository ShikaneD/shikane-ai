using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Services;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class CloudflareWorkersAiImageGenerationProviderTests
{
    [Fact]
    public void ProviderRemainsDisabledUntilFreePlanIsExplicitlyConfirmed()
    {
        var provider = new CloudflareWorkersAiImageGenerationProvider(
            new HttpClient(new StubHandler((_, _) =>
                throw new InvalidOperationException("The disabled provider must not make requests."))),
            Options.Create(new CloudflareImageGenerationOptions
            {
                Enabled = true,
                AccountId = "0123456789abcdef0123456789abcdef",
                ApiToken = "test-token"
            }));

        Assert.False(provider.IsAvailable);
    }

    [Fact]
    public async Task SendsAuthenticatedTextPromptAndReturnsActualJpegBytes()
    {
        var image = new byte[] { 0xff, 0xd8, 0xff, 0xd9 };
        var handler = new StubHandler(async (request, cancellationToken) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal(
                "https://api.cloudflare.com/client/v4/accounts/0123456789abcdef0123456789abcdef/ai/run/@cf/black-forest-labs/flux-1-schnell",
                request.RequestUri?.ToString());
            Assert.Equal("Bearer", request.Headers.Authorization?.Scheme);
            Assert.Equal("test-token", request.Headers.Authorization?.Parameter);

            var json = await request.Content!.ReadAsStringAsync(cancellationToken);
            using var body = JsonDocument.Parse(json);
            Assert.Equal("Create a fisherman image", body.RootElement.GetProperty("prompt").GetString());
            Assert.Equal(4, body.RootElement.GetProperty("steps").GetInt32());

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { result = new { image = Convert.ToBase64String(image) } })
            };
        });
        var provider = CreateProvider(handler);

        var result = await provider.GenerateAsync(
            new ImageGenerationProviderRequest(
                ImageGenerationOperation.Generate,
                "Create a fisherman image",
                "",
                "",
                null,
                1,
                null,
                null),
            new Progress<int>(),
            CancellationToken.None);

        Assert.Single(result);
        Assert.Equal("image/jpeg", result[0].MediaType);
        Assert.Equal(image, result[0].Content);
    }

    [Fact]
    public async Task RateLimitResponseIsReportedWithoutExposingProviderBody()
    {
        var provider = CreateProvider(new StubHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("sensitive provider response")
            })));

        var exception = await Assert.ThrowsAsync<ImageGenerationException>(() => provider.GenerateAsync(
            new ImageGenerationProviderRequest(
                ImageGenerationOperation.Generate,
                "Create an image",
                "",
                "",
                null,
                1,
                null,
                null),
            new Progress<int>(),
            CancellationToken.None));

        Assert.Contains("free daily allowance", exception.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("sensitive provider response", exception.Message, StringComparison.Ordinal);
    }

    private static CloudflareWorkersAiImageGenerationProvider CreateProvider(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        return new CloudflareWorkersAiImageGenerationProvider(
            client,
            Options.Create(new CloudflareImageGenerationOptions
            {
                Enabled = true,
                FreePlanConfirmed = true,
                AccountId = "0123456789abcdef0123456789abcdef",
                ApiToken = "test-token",
                Steps = 4
            }));
    }

    private sealed class StubHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
