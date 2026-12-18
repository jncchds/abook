using ABook.Core.Interfaces;
using ABook.Core.Models;
using Allm.Http;
using Allm.Images;

namespace ABook.Infrastructure.Llm;

/// <param name="handler">Tests only; null means Allm's shared connection pool.</param>
public sealed class ImageGeneratorFactory(HttpMessageHandler? handler = null) : IImageGeneratorFactory
{
    private readonly AllmClientOptions _options = new() { Handler = handler };

    public ILlmImageGenerator Create(IImageGenSettings settings) => new ImageClient(Endpoint(settings), _options);

    internal static ImageEndpoint Endpoint(IImageGenSettings settings) => new()
    {
        Kind = settings.ImageProvider switch
        {
            null or ImageProvider.ZImage => ImageProviderKind.ZImage,
            ImageProvider.UnslothStudio => ImageProviderKind.UnslothStudio,
            _ => throw new NotSupportedException($"Image provider {settings.ImageProvider} is not supported."),
        },
        BaseUrl = string.IsNullOrWhiteSpace(settings.ImageEndpoint)
            ? throw new InvalidOperationException("No image endpoint is configured.")
            : new Uri(settings.ImageEndpoint.Trim()),
        ApiKey = settings.ImageApiKey,
        Model = settings.ImageModel,
        Timeout = TimeSpan.FromMilliseconds(settings.ImageTimeoutMs is > 0 ? settings.ImageTimeoutMs.Value : ImageGenDefaults.TimeoutMs),
        // Unset: 8 steps at cfg 1.0 on Z-Image, Studio's own defaults on Unsloth Studio.
        DefaultSteps = settings.ImageSteps is > 0 ? settings.ImageSteps : null,
        DefaultGuidance = settings.ImageCfg is > 0 ? settings.ImageCfg : null,
        // A render that timed out is probably still running on the GPU.
        RetryTimeouts = false,
    };
}
