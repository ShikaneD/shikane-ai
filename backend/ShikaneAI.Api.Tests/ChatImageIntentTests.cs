using System.Runtime.CompilerServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using ShikaneAI.Api.Data;
using ShikaneAI.Api.Services;
using Xunit;

namespace ShikaneAI.Api.Tests;

public sealed class ChatImageIntentTests
{
    [Theory]
    [InlineData("Create an animated fisherman sitting in a boat.", false, ChatImageOperation.Generate)]
    [InlineData("Create a futuristic African city at sunset.", false, ChatImageOperation.Generate)]
    [InlineData("Create an animated short film about a fisherman.", false, ChatImageOperation.None)]
    [InlineData("Make the buildings taller and add flying cars.", true, ChatImageOperation.Edit)]
    [InlineData("Create three variations.", true, ChatImageOperation.Variation)]
    [InlineData("Write Python code that generates an image.", false, ChatImageOperation.None)]
    [InlineData("Create an SVG logo.", false, ChatImageOperation.None)]
    [InlineData("Explain how image resizing works.", false, ChatImageOperation.None)]
    [InlineData("Create a city development plan.", false, ChatImageOperation.None)]
    public void DetectsVisualRequestsWithoutCapturingProgrammingQuestions(
        string prompt,
        bool hasImageContext,
        ChatImageOperation expected) =>
        Assert.Equal(expected, ChatImageIntentDetector.Detect(prompt, hasImageContext));

    [Fact]
    public async Task ImageGenerationRequestReturnsUnavailableInsteadOfChatGeneratedCode()
    {
        await using var db = CreateDatabase();
        var llm = new FixedLlmProvider("Here is SVG code...");
        var chat = CreateService(db, llm);

        var events = await CollectAsync(chat.SendAsync(
            new ChatRequest(null, "Create an image of a futuristic city at sunset."),
            "user-1",
            CancellationToken.None));

        Assert.Equal(0, llm.CallCount);
        Assert.Contains(events, item => EventText(item)?.Contains(
            "Image generation is currently unavailable", StringComparison.Ordinal) == true);
        Assert.DoesNotContain(events, item => EventText(item)?.Contains("SVG code", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("Explain photosynthesis.")]
    [InlineData("Write Python code that generates an image.")]
    public async Task OrdinaryAndProgrammingRequestsContinueToUseTheChatModel(string prompt)
    {
        await using var db = CreateDatabase();
        const string code = "print('normal chat response')";
        var llm = new FixedLlmProvider(code);
        var chat = CreateService(db, llm);

        var events = await CollectAsync(chat.SendAsync(
            new ChatRequest(null, prompt),
            "user-1",
            CancellationToken.None));

        Assert.Equal(1, llm.CallCount);
        Assert.Contains(events, item => EventText(item) == code);
    }

    [Fact]
    public async Task UserCannotUseAnotherUsersConversationInChat()
    {
        await using var db = CreateDatabase();
        var conversation = new ShikaneAI.Api.Domain.Conversation
        {
            OwnerUserId = "user-a",
            Title = "Private conversation"
        };
        db.Conversations.Add(conversation);
        db.Messages.Add(new ShikaneAI.Api.Domain.Message
        {
            OwnerUserId = "user-a",
            ConversationId = conversation.Id,
            Role = "assistant",
            Content = "Private prior response"
        });
        await db.SaveChangesAsync();

        var llm = new FixedLlmProvider("should not be called");
        var chat = CreateService(db, llm);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => CollectAsync(chat.SendAsync(
            new ChatRequest(conversation.Id, "Read this other conversation."),
            "user-b",
            CancellationToken.None)));

        Assert.Equal(0, llm.CallCount);
        Assert.Equal(1, await db.Messages.CountAsync());
    }

    private static ShikaneDbContext CreateDatabase() =>
        new(new DbContextOptionsBuilder<ShikaneDbContext>()
            .UseInMemoryDatabase($"chat-image-tests-{Guid.NewGuid():N}")
            .Options);

    [Fact]
    public async Task ImageGenerationPersistsOwnedImageAndReturnsItWithTheCompletedMessage()
    {
        await using var db = CreateDatabase();
        var provider = new FixedImageProvider();
        var chat = CreateService(db, new FixedLlmProvider("not used"), provider);

        var events = await CollectAsync(chat.SendAsync(
            new ChatRequest(null, "Generate an image of a fisherman in a boat."),
            "user-1",
            CancellationToken.None));

        var assistantMessage = await db.Messages.SingleAsync(message => message.Role == "assistant");
        var imageBytes = new byte[] { 0xff, 0xd8, 0xff, 0xd9 };
        var expectedDataUrl = "data:image/jpeg;base64," + Convert.ToBase64String(imageBytes);
        Assert.Equal("user-1", assistantMessage.OwnerUserId);
        Assert.Equal(expectedDataUrl, assistantMessage.ImageDataUrl);
        Assert.Equal(expectedDataUrl, EventProperty(events.Single(item => item.Type == "done"), "imageDataUrl"));
    }

    private static ChatService CreateService(
        ShikaneAI.Api.Data.ShikaneDbContext db,
        ILlmProvider llm,
        params IImageGenerationProvider[] providers) =>
        new(
            db,
            llm,
            new TavilySearchProvider(new HttpClient(), Options.Create(new TavilyOptions())),
            Options.Create(new LlmOptions()),
            new ImageGenerationProviderCatalog(providers));

    private static async Task<List<ChatEvent>> CollectAsync(IAsyncEnumerable<ChatEvent> stream)
    {
        var events = new List<ChatEvent>();
        await foreach (var item in stream)
            events.Add(item);
        return events;
    }

    private static string? EventText(ChatEvent chatEvent) =>
        chatEvent.Type == "token"
            ? chatEvent.Data.GetType().GetProperty("text")?.GetValue(chatEvent.Data) as string
            : null;

    private static string? EventProperty(ChatEvent chatEvent, string name) =>
        chatEvent.Data.GetType().GetProperty(name)?.GetValue(chatEvent.Data) as string;

    private sealed class FixedImageProvider : IImageGenerationProvider
    {
        public ImageGenerationProviderCapabilities Capabilities { get; } =
            new("Test", "test-model", true, false, false, [], []);
        public bool IsAvailable => true;

        public Task<IReadOnlyList<GeneratedImage>> GenerateAsync(
            ImageGenerationProviderRequest request,
            IProgress<int> progress,
            CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<GeneratedImage>>(
                [new GeneratedImage([0xff, 0xd8, 0xff, 0xd9], "image/jpeg", 0, 0, "test-model")]);
    }

    private sealed class FixedLlmProvider(string response) : ILlmProvider
    {
        public string ProviderName => "Test";
        public string Model => "test-model";
        public int CallCount { get; private set; }

        public async IAsyncEnumerable<string> StreamAsync(
            IReadOnlyList<ChatTurn> turns,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            CallCount++;
            await Task.Yield();
            cancellationToken.ThrowIfCancellationRequested();
            yield return response;
        }
    }
}
