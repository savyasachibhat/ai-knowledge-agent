using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Real integration test against the real Voyage AI API - self-skips when no key is
/// configured. Shares LiveApiFixture's already-seeded DocumentSearchService with the other
/// live tests in this collection, so this test only costs one additional Voyage search call,
/// not a fresh seed.
/// </summary>
[Collection("Live API tests")]
public class DocumentSearchServiceTests(LiveApiFixture fixture)
{
    [Fact]
    public async Task SearchAsync_Finds_The_Right_Document_For_A_Paraphrased_Query()
    {
        if (!fixture.HasVoyageKey)
        {
            return;
        }

        // Deliberately phrased with no word overlap with the "Damaged item policy" document's
        // text ("broken" vs. "damaged") - this is the actual point of semantic search over
        // keyword matching, confirmed manually during development with several real queries.
        var results = await fixture.SearchService.SearchAsync("my product arrived broken, what can I do?", topK: 1, CancellationToken.None);

        Assert.Single(results);
        Assert.Equal("Damaged item policy", results[0].Title);
    }
}
