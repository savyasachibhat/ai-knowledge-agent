using System.Net;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Milestone 7 (full scope) - unit test for the model-fallback retry branching, with no
/// network call involved. Forcing a *real* Anthropic 5xx/overloaded response on demand isn't
/// something you can safely or politely do (that would mean deliberately degrading service
/// or burning rate-limit budget hoping for a transient failure), so instead the actual network
/// call is injected as a delegate and this test fakes it: throw on the primary model, succeed
/// on the fallback. Anthropic5xxException/AnthropicRateLimitException have a public
/// constructor taking a real HttpRequestException, so a realistic exception can be
/// constructed here without any HTTP traffic.
/// </summary>
public class ClaudeChatServiceFallbackTests
{
    private static ClaudeChatService CreateService(string primaryModel = "primary-model", string fallbackModel = "fallback-model")
    {
        var options = Options.Create(new AnthropicOptions
        {
            ApiKey = "test-key-not-used",
            Model = primaryModel,
            FallbackModel = fallbackModel,
        });

        return new ClaudeChatService(
            new AnthropicClient { ApiKey = "test-key-not-used" },
            options,
            NullLogger<ClaudeChatService>.Instance,
            new TokenUsageTracker(options));
    }

    // Message has `required` members that cascade through nested types (Usage, etc.), so
    // hand-building one via an object initializer means satisfying every required property
    // in the whole graph. Deserializing a minimal-but-valid JSON message (the same shape the
    // SDK itself parses from a real HTTP response) sidesteps that entirely - the fallback
    // test only needs object identity, not real content.
    private static Message CreateFakeMessage()
    {
        const string json = """
            {
              "id": "msg_test",
              "type": "message",
              "role": "assistant",
              "content": [],
              "model": "claude-haiku-4-5",
              "stop_reason": "end_turn",
              "stop_sequence": null,
              "usage": { "input_tokens": 1, "output_tokens": 1 }
            }
            """;
        return JsonSerializer.Deserialize<Message>(json)!;
    }

    [Fact]
    public async Task CreateWithFallbackAsync_RetriesWithFallbackModel_OnServerError()
    {
        var service = CreateService();
        var attemptedModels = new List<string>();
        var fakeResponse = CreateFakeMessage();

        var (response, modelUsed) = await service.CreateWithFallbackAsync((model, ct) =>
        {
            attemptedModels.Add(model);
            if (model == "primary-model")
            {
                throw new Anthropic5xxException(new HttpRequestException("Simulated outage", null, HttpStatusCode.ServiceUnavailable))
                {
                    StatusCode = HttpStatusCode.ServiceUnavailable,
                    ResponseBody = "{}",
                };
            }
            return Task.FromResult(fakeResponse);
        }, CancellationToken.None);

        Assert.Equal(["primary-model", "fallback-model"], attemptedModels);
        Assert.Equal("fallback-model", modelUsed);
        Assert.Same(fakeResponse, response);
    }

    [Fact]
    public async Task CreateWithFallbackAsync_RetriesWithFallbackModel_OnRateLimit()
    {
        var service = CreateService();
        var attemptedModels = new List<string>();
        var fakeResponse = CreateFakeMessage();

        var (_, modelUsed) = await service.CreateWithFallbackAsync((model, ct) =>
        {
            attemptedModels.Add(model);
            if (model == "primary-model")
            {
                throw new AnthropicRateLimitException(new HttpRequestException("Simulated rate limit", null, HttpStatusCode.TooManyRequests))
                {
                    StatusCode = HttpStatusCode.TooManyRequests,
                    ResponseBody = "{}",
                };
            }
            return Task.FromResult(fakeResponse);
        }, CancellationToken.None);

        Assert.Equal(["primary-model", "fallback-model"], attemptedModels);
        Assert.Equal("fallback-model", modelUsed);
    }

    [Fact]
    public async Task CreateWithFallbackAsync_DoesNotFallBack_WhenPrimarySucceeds()
    {
        var service = CreateService();
        var attemptedModels = new List<string>();
        var fakeResponse = CreateFakeMessage();

        var (_, modelUsed) = await service.CreateWithFallbackAsync((model, ct) =>
        {
            attemptedModels.Add(model);
            return Task.FromResult(fakeResponse);
        }, CancellationToken.None);

        Assert.Equal(["primary-model"], attemptedModels);
        Assert.Equal("primary-model", modelUsed);
    }
}
