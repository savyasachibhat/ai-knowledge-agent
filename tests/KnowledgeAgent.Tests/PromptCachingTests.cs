using System.Text.Json;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Services;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Milestone 7 (full scope, prompt caching) - confirms the request is built correctly at the
/// wire level, with no network call. Caching doesn't actually engage live on this harness's
/// system prompt (Claude Haiku 4.5 needs 4,096+ tokens to cache at all - see
/// PromptEvalService.BuildCacheableSystem's comment for the full story, confirmed via a
/// WebSearch, not a guess), so this test is deliberately scoped to what can honestly be
/// verified without spending real API credits chasing a token-count threshold: that
/// cache_control is actually present in the serialized request.
/// </summary>
public class PromptCachingTests
{
    [Fact]
    public void BuildCacheableSystem_SetsCacheControlOnTheTextBlock()
    {
        var system = PromptEvalService.BuildCacheableSystem("some system prompt");

        var block = Assert.Single(system);
        Assert.Equal("some system prompt", block.Text);
        Assert.NotNull(block.CacheControl);
    }

    [Fact]
    public void BuildCacheableSystem_SerializesWithTheRealAnthropicCacheControlShape()
    {
        var system = PromptEvalService.BuildCacheableSystem("some system prompt");

        var parameters = new MessageCreateParams
        {
            Model = "claude-haiku-4-5",
            MaxTokens = 300,
            System = system,
            Messages = [new UserMessageParam { Content = "hi" }],
        };

        var json = JsonSerializer.Serialize(parameters);
        using var doc = JsonDocument.Parse(json);
        var systemBlock = doc.RootElement.GetProperty("RawBodyData").GetProperty("system")[0];

        Assert.Equal("some system prompt", systemBlock.GetProperty("text").GetString());
        Assert.Equal("ephemeral", systemBlock.GetProperty("cache_control").GetProperty("type").GetString());
    }
}
