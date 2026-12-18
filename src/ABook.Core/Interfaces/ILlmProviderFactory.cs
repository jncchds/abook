using ABook.Core.Models;

namespace ABook.Core.Interfaces;

/// <summary>
/// Turns a book's LLM settings into Allm clients (github.com/jncchds/ALLM). Allm owns everything between abook and
/// the provider: the wire formats, timeouts, retries, parameter fallback and error classification
/// (<see cref="LlmException"/>). Clients are cheap — make one per use.
/// </summary>
public interface ILlmProviderFactory
{
    ILlmChatClient CreateChatClient(LlmConfiguration config);

    /// <summary>A client for the embedding model. Embed through <see cref="EmbeddingExtensions.EmbedTextAsync"/>.</summary>
    ILlmEmbeddingClient CreateEmbeddingClient(LlmConfiguration config);

    /// <summary>Frees the text model's VRAM before an image render run. Only Ollama does anything.</summary>
    ILlmModelUnloader CreateModelUnloader(LlmConfiguration config);

    /// <summary>Downloads models on the Ollama server at <paramref name="endpoint"/>.</summary>
    ILlmModelPuller CreateModelPuller(string endpoint);

    /// <summary>Lists a provider's models; a blank <paramref name="endpoint"/> means the provider's public address.</summary>
    ILlmModelLister CreateModelLister(LlmProvider provider, string? endpoint, string? apiKey);
}

public static class EmbeddingExtensions
{
    /// <summary>
    /// One text's vector, embedded exactly as given. Allm would add the model family's task prefix
    /// (<c>search_document: </c>…) by default; the vectors already stored were made without it, and mixing the two
    /// ruins the search.
    /// </summary>
    public static async Task<float[]> EmbedTextAsync(this ILlmEmbeddingClient client, string text, CancellationToken ct = default) =>
        (await client.EmbedAsync(new EmbeddingRequest { Inputs = [text], ApplyTaskPrefix = false }, ct)).Vectors[0];
}
