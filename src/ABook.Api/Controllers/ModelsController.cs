using ABook.Core.Interfaces;
using ABook.Core.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace ABook.Api.Controllers;

/// <summary>
/// Lists provider models and pulls Ollama models. Signed-in users only: both make the server issue
/// requests (the model list to a caller-supplied endpoint, the pull a potentially huge download).
/// </summary>
[ApiController]
[Route("api")]
[Authorize]
public class ModelsController : ControllerBase
{
    private readonly ILlmProviderFactory _llmFactory;
    private readonly IConfiguration _config;
    private readonly ILogger<ModelsController> _logger;

    public ModelsController(ILlmProviderFactory llmFactory, IConfiguration config, ILogger<ModelsController> logger)
    {
        _llmFactory = llmFactory;
        _config = config;
        _logger = logger;
    }

    private string OllamaEndpoint =>
        _config["Ollama:Endpoint"] ?? "http://host.docker.internal:11434";

    /// <remarks>
    /// The API key is read from the <c>X-Api-Key</c> header so it stays out of URLs and access logs;
    /// the <c>apiKey</c> query parameter is still accepted for older clients.
    /// </remarks>
    [HttpGet("models")]
    public async Task<IActionResult> GetModels(
        [FromQuery] string? endpoint,
        [FromQuery] string? provider,
        [FromHeader(Name = "X-Api-Key")] string? apiKeyHeader,
        [FromQuery(Name = "apiKey")] string? apiKeyQuery)
    {
        var apiKey = string.IsNullOrWhiteSpace(apiKeyHeader) ? apiKeyQuery : apiKeyHeader;
        if (!Enum.TryParse<LlmProvider>(provider, ignoreCase: true, out var kind)) kind = LlmProvider.Ollama;
        var google = kind == LlmProvider.GoogleAIStudio;
        if (google && string.IsNullOrWhiteSpace(apiKey))
            return BadRequest(new { message = Texts.T("api.models.googleKey") });

        // Google and OpenAI have a public address; Google's is the only one, so a typed endpoint is ignored there.
        var url = google ? null
            : string.IsNullOrWhiteSpace(endpoint) ? (kind == LlmProvider.OpenAI ? null : OllamaEndpoint)
            : endpoint;
        try
        {
            var models = await _llmFactory.CreateModelLister(kind, url, apiKey).ListModelsAsync(HttpContext.RequestAborted);
            return Ok(models
                .Where(m => !google || m.Id.StartsWith("gemini", StringComparison.Ordinal))
                .OrderBy(m => m.Id)
                .Select(m => new { name = m.Id, size = m.SizeBytes ?? 0L }));
        }
        catch (LlmException ex)
        {
            return ModelListError(ex, kind, url);
        }
        catch (Exception ex) when (ex is UriFormatException or ArgumentException)
        {
            return BadRequest(new { message = Texts.T("api.models.badUrl", new { url }) });
        }
    }

    /// <summary>
    /// Reports a failed provider call as 502. The provider's own status must not be passed through: its 401
    /// (a missing or wrong API key) would look like our session expiring and sign the user out.
    /// </summary>
    private ObjectResult ModelListError(LlmException ex, LlmProvider kind, string? url)
    {
        switch (ex.Kind)
        {
            case LlmErrorKind.Unreachable: return StatusCode(503, new { message = Texts.T("api.models.unreachable") });
            case LlmErrorKind.Timeout: return StatusCode(504, new { message = Texts.T("api.models.timeout") });
            case LlmErrorKind.Configuration: return BadRequest(new { message = Texts.T("api.models.badUrl", new { url }) });
        }
        if (ex.HttpStatus is not (>= 400 and var status))
        {
            _logger.LogWarning(ex, "Unexpected model list response from {Provider} at {Endpoint}", kind, url);
            return StatusCode(502, new { message = Texts.T("api.models.unexpected") });
        }
        var key = ex.Kind switch
        {
            LlmErrorKind.Auth => "api.models.upstreamKey",
            LlmErrorKind.NotFound => "api.models.upstreamUrl",
            _ => "api.models.upstream",
        };
        var name = kind switch
        {
            LlmProvider.GoogleAIStudio => "Google AI Studio",
            LlmProvider.OpenAICompatible => Texts.T("api.models.openAiCompatible"),
            _ => kind.ToString(),
        };
        return StatusCode(502, new { message = Texts.T(key, new { provider = name, status, reason = ReasonPhrases.GetReasonPhrase(status) }) });
    }

    /// <summary>
    /// Downloads a model on the configured Ollama server: server-sent events with <c>status</c>, <c>total</c> and
    /// <c>completed</c>, the last one "success" — or <c>error</c>, as the status line is long gone when a download fails.
    /// Closing the request stops the download.
    /// </summary>
    [HttpPost("ollama/pull")]
    public async Task PullModel([FromBody] PullModelRequest req)
    {
        Response.ContentType = "text/event-stream";
        Response.Headers["Cache-Control"] = "no-cache";
        Response.Headers["X-Accel-Buffering"] = "no";
        var ct = HttpContext.RequestAborted;

        async Task SendAsync(object data)
        {
            await Response.WriteAsync($"data: {JsonSerializer.Serialize(data)}\n\n", ct);
            await Response.Body.FlushAsync(ct);
        }

        try
        {
            await foreach (var step in _llmFactory.CreateModelPuller(OllamaEndpoint).PullAsync(req.Model, ct))
                await SendAsync(new { status = step.Status, total = step.Total, completed = step.Completed });
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            _logger.LogDebug("Ollama pull cancelled by client.");
        }
        catch (LlmException ex)
        {
            _logger.LogWarning(ex, "Ollama could not pull {Model}", req.Model);
            await SendAsync(new
            {
                error = ex.Kind switch
                {
                    LlmErrorKind.Unreachable => Texts.T("api.models.unreachable"),
                    LlmErrorKind.Timeout => Texts.T("api.models.timeout"),
                    _ => ex.ProviderMessage ?? ex.Message,
                },
            });
        }
    }
}

public record PullModelRequest(string Model);
