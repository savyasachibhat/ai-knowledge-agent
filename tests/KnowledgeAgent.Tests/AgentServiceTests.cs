using KnowledgeAgent.Api.Services;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Real integration test against both the real Voyage AI and Anthropic APIs - self-skips
/// when either key is missing. Asks a policy question that should make Claude decide, on its
/// own, to call the search_documents tool before answering. Shares LiveApiFixture's
/// already-seeded DocumentSearchService, so this test only costs one Voyage search call plus
/// Claude's tool-use round trip.
/// </summary>
[Collection("Live API tests")]
public class AgentServiceTests(LiveApiFixture fixture)
{
    [Fact]
    public async Task AskAsync_Uses_The_Search_Tool_And_Answers_Correctly()
    {
        if (!fixture.HasVoyageKey || !fixture.HasAnthropicKey)
        {
            return;
        }

        var agentService = new AgentService(fixture.AnthropicClient!, fixture.SearchService, Microsoft.Extensions.Options.Options.Create(fixture.AnthropicOptions!), fixture.TokenUsageTracker);

        var response = await agentService.AskAsync("what happens if my order arrives damaged?", CancellationToken.None);

        Assert.False(response.HitIterationLimit);
        Assert.Contains(response.ToolCalls, call => call.ToolName == "search_documents");
        Assert.Contains("48", response.Answer);
    }
}
