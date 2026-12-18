using ABook.Api.Controllers;
using ABook.Infrastructure.Llm;
using Allm.Testing;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace ABook.Tests;

public class OllamaPullTests
{
    private static async Task<string> PullAsync(FakeReply reply)
    {
        var server = new FakeLlmServer().Enqueue(reply);
        var config = new ConfigurationBuilder().AddInMemoryCollection(
            new Dictionary<string, string?> { ["Ollama:Endpoint"] = FakeLlmServer.BaseHost }).Build();
        var http = new DefaultHttpContext();
        var body = new MemoryStream();
        http.Response.Body = body;
        var controller = new ModelsController(new LlmProviderFactory(server), config, NullLogger<ModelsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        await controller.PullModel(new PullModelRequest("llama3.2:3b"));
        Assert.Equal("/api/pull", server.LastRequest.Path);
        Assert.Contains("llama3.2:3b", server.LastRequest.Body);
        return System.Text.Encoding.UTF8.GetString(body.ToArray());
    }

    [Fact]
    public async Task Progress_IsPassedOn_UntilSuccess()
    {
        var events = await PullAsync(FakeReply.Pull(new LlmPullProgress("pulling manifest"), new LlmPullProgress("pulling abc", 200, 50)));
        Assert.Contains("""data: {"status":"pulling abc","total":200,"completed":50}""", events);
        Assert.Contains("\"status\":\"success\"", events);
        Assert.DoesNotContain("error", events);
    }

    [Fact]
    public async Task AnUnknownModel_EndsWithOllamasError()
    {
        var events = await PullAsync(FakeReply.PullFails("pull model manifest: file does not exist", new LlmPullProgress("pulling manifest")));
        Assert.EndsWith("data: {\"error\":\"pull model manifest: file does not exist\"}\n\n", events);
    }

    [Fact]
    public async Task ADownloadThatStopsHalfway_IsNotASuccess()
    {
        var events = await PullAsync(FakeReply.PullEndsEarly(new LlmPullProgress("pulling abc", 200, 50)));
        Assert.Contains("data: {\"error\":", events);
    }
}
