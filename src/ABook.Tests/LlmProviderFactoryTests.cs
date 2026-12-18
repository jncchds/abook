using System.Reflection;
using ABook.Agents;
using ABook.Core.Interfaces;
using ABook.Core.Models;
using ABook.Infrastructure.Llm;
using Allm.Testing;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

/// <summary>
/// A book's LLM settings on their way to the provider, and the reply on its way back, against Allm's fake server:
/// what abook chooses, not the wire formats Allm tests itself.
/// </summary>
public class LlmProviderFactoryTests
{
    private const string Schema = """{"type":"object","properties":{"a":{"type":"string"}}}""";

    private static LlmConfiguration Config(LlmProvider provider, string? effort = null) => new()
    {
        Provider = provider,
        Endpoint = FakeLlmServer.BaseHost + provider switch
        {
            LlmProvider.Ollama => "",
            LlmProvider.GoogleAIStudio => "/v1beta/openai",   // as saved before Gemini's own API was used
            _ => "/v1",
        },
        ApiKey = "key",
        ModelName = provider == LlmProvider.GoogleAIStudio ? "gemini-2.5-flash" : "some-model",
        EmbeddingModelName = "nomic-embed-text",
        ReasoningEffort = effort,
    };

    /// <summary>Runs one call the way every agent does.</summary>
    private static async Task<(string? Result, Exception? Failure, Recorder Recorded)> RunAsync(FakeLlmServer server, LlmConfiguration config, string? schema = null)
    {
        var repo = DispatchProxy.Create<IBookRepository, Recorder>();
        var notifier = DispatchProxy.Create<IBookNotifier, Recorder>();
        var recorder = (Recorder)(object)repo;
        ((Recorder)(object)notifier).Tokens = recorder.Tokens;
        var factory = new LlmProviderFactory(server);
        var agent = new TestAgent(repo, factory, notifier);
        try { return (await agent.Run(factory.CreateChatClient(config), config, schema), null, recorder); }
        catch (Exception ex) { return (null, ex, recorder); }
    }

    [Theory]
    [InlineData(LlmProvider.Ollama)]
    [InlineData(LlmProvider.OpenAI)]
    [InlineData(LlmProvider.OpenAICompatible)]
    [InlineData(LlmProvider.GoogleAIStudio)]
    public async Task EveryProvider_StreamsContent_SavesReasoning_AndRecordsRealUsage(LlmProvider provider)
    {
        var server = new FakeLlmServer().Enqueue(FakeReply.WithReasoning("The fog came in.", "Weighing it"));
        var (result, failure, recorded) = await RunAsync(server, Config(provider));

        Assert.Null(failure);
        Assert.Equal("The fog came in.", result);
        Assert.Equal("The fog came in.", string.Concat(recorded.Tokens));
        Assert.Contains("Weighing it", Assert.Single(recorded.Messages).Content);
        Assert.Equal((11, false), (Assert.Single(recorded.Usage).PromptTokens, recorded.Usage[0].Failed));
    }

    [Theory]
    [InlineData(LlmProvider.Ollama)]
    [InlineData(LlmProvider.OpenAI)]
    [InlineData(LlmProvider.OpenAICompatible)]
    [InlineData(LlmProvider.GoogleAIStudio)]
    public async Task InlineThinkTags_NeverReachTheContent(LlmProvider provider)
    {
        var server = new FakeLlmServer().Enqueue(FakeReply.Ok("<think>plan it</think>\n\nThe prose, with a <"));
        var (result, _, recorded) = await RunAsync(server, Config(provider));
        Assert.Equal("The prose, with a <", result);
        Assert.Equal(result, string.Concat(recorded.Tokens).Trim());
        Assert.Contains("plan it", Assert.Single(recorded.Messages).Content);
    }

    [Theory]
    [InlineData(LlmProvider.Ollama)]
    [InlineData(LlmProvider.OpenAI)]
    [InlineData(LlmProvider.OpenAICompatible)]
    [InlineData(LlmProvider.GoogleAIStudio)]
    public async Task Schema_IsSent(LlmProvider provider)
    {
        var server = new FakeLlmServer { Default = FakeReply.Ok("""{"a":"b"}""") };
        await RunAsync(server, Config(provider), Schema);
        Assert.True(server.LastRequest.Has(LlmParam.JsonSchema));
        // OpenAI refuses a strict schema with optional properties; local servers need strict to enforce it.
        if (provider == LlmProvider.OpenAI) Assert.DoesNotContain("\"strict\":true", server.LastRequest.Body);
        if (provider == LlmProvider.OpenAICompatible) Assert.Contains("\"strict\":true", server.LastRequest.Body);
    }

    [Fact]
    public async Task ReasoningEffort_IsNotSentToOpenAICompatibleServers()
    {
        var server = new FakeLlmServer();
        await RunAsync(server, Config(LlmProvider.OpenAICompatible, "high"));
        Assert.False(server.LastRequest.Has(LlmParam.ReasoningEffort));
    }

    [Theory]
    [InlineData("none", "\"thinkingBudget\":0")]
    [InlineData("low", "\"thinkingBudget\":1024")]
    [InlineData(null, "\"includeThoughts\":true")]   // the model's own budget, thoughts still shown
    public async Task Gemini_UsesItsOwnApi_AndFollowsReasoningEffort(string? effort, string expected)
    {
        var server = new FakeLlmServer();
        await RunAsync(server, Config(LlmProvider.GoogleAIStudio, effort));
        Assert.Equal("/v1beta/models/gemini-2.5-flash:streamGenerateContent", server.LastRequest.Path);
        Assert.Contains(expected, server.LastRequest.Body.Replace(" ", ""));
    }

    [Fact]
    public async Task AReplyTheProviderStopped_Fails_AndSaysWhy()
    {
        var server = new FakeLlmServer { Default = new FakeReply { Text = "Half a sen", Finish = "content_filter" } };
        var (_, failure, recorded) = await RunAsync(server, Config(LlmProvider.GoogleAIStudio));
        Assert.Equal(LlmErrorKind.Filtered, Assert.IsType<LlmException>(failure).Kind);
        Assert.Contains("SAFETY", Assert.Single(recorded.Usage).FailureReason);
    }

    [Fact]
    public async Task ASlowReply_TimesOutOnce_AndIsNotSentAgain()
    {
        var server = new FakeLlmServer { Default = FakeReply.Ok("late") with { HeaderDelay = TimeSpan.FromSeconds(30) } };
        var config = Config(LlmProvider.OpenAICompatible);
        config.TimeoutMs = 100;
        var (_, failure, recorded) = await RunAsync(server, config);
        Assert.Equal(LlmErrorKind.Timeout, Assert.IsType<LlmException>(failure).Kind);
        Assert.Equal("Timed out after 100ms", Assert.Single(recorded.Usage).FailureReason);
        Assert.Equal(1, server.CallCount);
    }

    [Theory]
    [InlineData(LlmProvider.Ollama, "/api/embed")]
    [InlineData(LlmProvider.OpenAI, "/v1/embeddings")]
    [InlineData(LlmProvider.OpenAICompatible, "/v1/embeddings")]
    [InlineData(LlmProvider.GoogleAIStudio, "/v1beta/openai/embeddings")]
    public async Task Embeddings_SendTheTextAsIs_LikeTheStoredVectors(LlmProvider provider, string path)
    {
        var server = new FakeLlmServer { Default = FakeReply.Vectors([1f, 2f]) };
        var vector = await new LlmProviderFactory(server).CreateEmbeddingClient(Config(provider)).EmbedTextAsync("Fog");
        Assert.Equal([1f, 2f], vector);
        Assert.Equal((path, "nomic-embed-text"), (server.LastRequest.Path, server.LastRequest.Model));
        Assert.Contains("\"Fog\"", server.LastRequest.Body);   // no "search_document: "
    }

    [Fact]
    public async Task OneUsersSpentQuota_DoesNotBlockAnother()
    {
        var server = new FakeLlmServer().Enqueue(FakeReply.Fail(FakeErrorKind.QuotaPerDay));
        var config = Config(LlmProvider.OpenAI);
        config.ModelName = "quota-model";
        Assert.NotNull((await RunAsync(server, config)).Failure);
        config.ApiKey = "another user's";
        Assert.Null((await RunAsync(server, config)).Failure);
    }

    [Fact]
    public void Google_NeedsAKey() => Assert.Throws<InvalidOperationException>(() =>
        new LlmProviderFactory().CreateChatClient(new LlmConfiguration { Provider = LlmProvider.GoogleAIStudio }));

    [Fact]
    public async Task OnlyOllama_UnloadsItsModel()
    {
        var server = new FakeLlmServer();
        var factory = new LlmProviderFactory(server);
        Assert.False(await factory.CreateModelUnloader(Config(LlmProvider.OpenAICompatible)).UnloadAsync());
        Assert.Equal(0, server.CallCount);
    }

    private sealed class TestAgent(IBookRepository repo, ILlmProviderFactory factory, IBookNotifier notifier)
        : AgentBase(repo, factory, null!, notifier, new AgentRunStateService(null!, NullLogger<AgentRunStateService>.Instance), NullLoggerFactory.Instance)
    {
        public Task<string> Run(ILlmChatClient client, LlmConfiguration config, string? schema) => StreamResponseAsync(
            client, config, [LlmMessage.System("Write."), LlmMessage.User("Fog.")], 1, null, AgentRole.Writer, CancellationToken.None, jsonSchema: schema);
    }

    /// <summary>A repository and notifier that only remember what an LLM call writes.</summary>
    public class Recorder : DispatchProxy
    {
        public List<string> Tokens { get; set; } = [];
        public List<AgentMessage> Messages { get; } = [];
        public List<TokenUsageRecord> Usage { get; } = [];

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            switch (method!.Name)
            {
                case nameof(IBookNotifier.StreamTokenAsync): Tokens.Add((string)args![3]!); break;
                case nameof(IBookRepository.AddTokenUsageAsync):
                    Usage.Add((TokenUsageRecord)args![0]!);
                    return Task.FromResult(Usage[^1]);
                case nameof(IBookRepository.AddMessageAsync):
                    Messages.Add((AgentMessage)args![0]!);
                    return Task.FromResult(Messages[^1]);
            }
            return Task.CompletedTask;
        }
    }
}
