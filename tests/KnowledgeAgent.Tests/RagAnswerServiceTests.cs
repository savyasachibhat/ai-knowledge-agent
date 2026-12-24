using KnowledgeAgent.Api.Services;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Real integration test against both the real Voyage AI and Anthropic APIs - self-skips
/// when either key is missing. Shares LiveApiFixture's already-seeded DocumentSearchService,
/// so this test only costs one Voyage search call plus one Anthropic call.
/// </summary>
[Collection("Live API tests")]
public class RagAnswerServiceTests(LiveApiFixture fixture)
{
    [Fact]
    public async Task AskAsync_Answers_With_A_Citation_Pointing_To_The_Right_Document()
    {
        if (!fixture.HasVoyageKey || !fixture.HasAnthropicKey)
        {
            return;
        }

        var ragService = new RagAnswerService(fixture.AnthropicClient!, fixture.SearchService, Microsoft.Extensions.Options.Options.Create(fixture.AnthropicOptions!), fixture.TokenUsageTracker);

        var response = await ragService.AskAsync("what happens if my order arrives damaged?", topK: 2, CancellationToken.None);

        Assert.NotEmpty(response.Answer);
        Assert.Contains(response.SourceDocuments, title => title == "Damaged item policy");
        Assert.Contains(response.Citations, c => c.DocumentTitle == "Damaged item policy");
    }
}
