using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Real integration test against the real Voyage AI API - self-skips when no key is
/// configured. Deliberately makes only ONE search call (which internally costs 2 Voyage
/// requests: seeding + the query) because Voyage's free tier without a payment method on
/// file is rate-limited to 3 requests/minute - found by actually hitting it, not the docs.
/// </summary>
public class DocumentSearchServiceTests
{
    private static VoyageOptions? LoadOptionsOrNull()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<DocumentSearchServiceTests>()
            .Build();

        var apiKey = configuration["VoyageAi:ApiKey"];
        if (string.IsNullOrEmpty(apiKey))
        {
            return null;
        }

        return new VoyageOptions
        {
            ApiKey = apiKey,
            BaseUrl = configuration["VoyageAi:BaseUrl"] ?? "https://api.voyageai.com/v1",
            Model = configuration["VoyageAi:Model"] ?? "voyage-4-lite",
            OutputDimension = int.TryParse(configuration["VoyageAi:OutputDimension"], out var dim) ? dim : 512,
        };
    }

    [Fact]
    public async Task SearchAsync_Finds_The_Right_Document_For_A_Paraphrased_Query()
    {
        var options = LoadOptionsOrNull();
        if (options is null)
        {
            return;
        }

        using var httpClient = new HttpClient();
        var embeddingClient = new VoyageEmbeddingClient(new SingleClientFactory(httpClient), Options.Create(options));
        var searchService = new DocumentSearchService(embeddingClient);

        // Deliberately phrased with no word overlap with the "Damaged item policy" document's
        // text ("broken" vs. "damaged") - this is the actual point of semantic search over
        // keyword matching, confirmed manually during development with several real queries.
        var results = await searchService.SearchAsync("my product arrived broken, what can I do?", topK: 1, CancellationToken.None);

        Assert.Single(results);
        Assert.Equal("Damaged item policy", results[0].Title);
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
