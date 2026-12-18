using ABook.Core.Interfaces;
using ABook.Core.Models;
using Allm.Http;

namespace ABook.Infrastructure.Llm;

/// <param name="handler">Tests only; null means Allm's shared connection pool.</param>
public class LlmProviderFactory(HttpMessageHandler? handler = null) : ILlmProviderFactory
{
    /// <summary>Wait for the first chunk and the longest silence between two, when the settings give no timeout.</summary>
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMinutes(5);

    private readonly AllmClientOptions _options = new() { Handler = handler };

    public ILlmChatClient CreateChatClient(LlmConfiguration config)
    {
        RequireKey(config);
        return AllmFactory.Create(ChatEndpoint(config), _options);
    }

    public ILlmEmbeddingClient CreateEmbeddingClient(LlmConfiguration config)
    {
        RequireKey(config);
        return AllmFactory.Create(EmbeddingEndpoint(config), _options);
    }

    public ILlmModelUnloader CreateModelUnloader(LlmConfiguration config) =>
        AllmFactory.Create(ChatEndpoint(config), _options);

    public ILlmModelPuller CreateModelPuller(string endpoint) =>
        AllmFactory.Create(new LlmEndpoint
        {
            Kind = LlmProviderKind.Ollama,
            BaseUrl = Url(endpoint),
            Timeout = DefaultTimeout,   // also the longest silence while Ollama checks a big model it has downloaded
            MaxRetries = 0,
        }, _options);

    public ILlmModelLister CreateModelLister(LlmProvider provider, string? endpoint, string? apiKey) =>
        AllmFactory.Create(new LlmEndpoint
        {
            Kind = Kind(provider),
            BaseUrl = Url(endpoint),
            ApiKey = apiKey,
            Timeout = TimeSpan.FromSeconds(100),
            MaxRetries = 0,   // someone is waiting for the list
            MaxRateLimitRetries = 0,
        }, _options);

    internal static LlmEndpoint ChatEndpoint(LlmConfiguration config) => new()
    {
        Kind = Kind(config.Provider),
        BaseUrl = Url(config.Endpoint),
        ApiKey = config.ApiKey,
        Model = config.ModelName,
        Timeout = config.TimeoutMs is > 0 ? TimeSpan.FromMilliseconds(config.TimeoutMs.Value) : DefaultTimeout,
        // Waits of about 2, 4 and 8 s: "high demand" is common on Gemini's free tier.
        MaxRetries = 3,
        MaxRateLimitRetries = 3,
        RetryBaseDelay = TimeSpan.FromSeconds(2),
        // A slow local model would only be sent the whole prompt again.
        RetryTimeouts = false,
    };

    /// <summary>
    /// The chat endpoint with the embedding model. Google's embeddings stay on its OpenAI-compatible layer, which
    /// made the vectors already stored.
    /// </summary>
    internal static LlmEndpoint EmbeddingEndpoint(LlmConfiguration config)
    {
        var endpoint = ChatEndpoint(config) with { Model = config.EmbeddingModelName ?? config.ModelName };
        if (config.Provider != LlmProvider.GoogleAIStudio) return endpoint;
        var url = endpoint.BaseUrl?.ToString().TrimEnd('/');
        return endpoint with
        {
            Kind = LlmProviderKind.GeminiOpenAi,
            BaseUrl = url is null || url.EndsWith("/openai", StringComparison.OrdinalIgnoreCase) ? endpoint.BaseUrl : new Uri(url + "/openai"),
        };
    }

    private static LlmProviderKind Kind(LlmProvider provider) => provider switch
    {
        LlmProvider.Ollama => LlmProviderKind.Ollama,
        LlmProvider.OpenAI => LlmProviderKind.OpenAi,
        LlmProvider.OpenAICompatible => LlmProviderKind.OpenAiCompatible,
        LlmProvider.GoogleAIStudio => LlmProviderKind.Gemini,
        _ => throw new NotSupportedException($"Provider '{provider}' is not supported."),
    };

    private static Uri? Url(string? endpoint) => string.IsNullOrWhiteSpace(endpoint) ? null : new Uri(endpoint.Trim());

    private static void RequireKey(LlmConfiguration config)
    {
        if (config.Provider == LlmProvider.GoogleAIStudio && string.IsNullOrWhiteSpace(config.ApiKey))
            throw new InvalidOperationException("Google AI Studio requires an API key.");
    }
}
