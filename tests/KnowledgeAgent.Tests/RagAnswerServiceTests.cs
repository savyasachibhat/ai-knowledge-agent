using Anthropic;
using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Xunit;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Real integration test against both the real Voyage AI and Anthropic APIs - self-skips
/// when either key is missing. Deliberately a single AskAsync call (one Voyage search call
/// plus the seeding call, one Anthropic call) to stay inside Voyage's 3 requests/minute
/// no-payment-method limit, same reasoning as DocumentSearchServiceTests.
/// </summary>
public class RagAnswerServiceTests
{
    private static (VoyageOptions Voyage, AnthropicOptions Anthropic)? LoadOptionsOrNull()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<RagAnswerServiceTests>()
            .Build();

        var voyageKey = configuration["VoyageAi:ApiKey"];
        var anthropicKey = configuration["Anthropic:ApiKey"];
        if (string.IsNullOrEmpty(voyageKey) || string.IsNullOrEmpty(anthropicKey))
        {
            return null;
        }

        var voyage = new VoyageOptions
        {
            ApiKey = voyageKey,
            BaseUrl = configuration["VoyageAi:BaseUrl"] ?? "https://api.voyageai.com/v1",
            Model = configuration["VoyageAi:Model"] ?? "voyage-4-lite",
            OutputDimension = int.TryParse(configuration["VoyageAi:OutputDimension"], out var dim) ? dim : 512,
        };

        var anthropic = new AnthropicOptions
        {
            ApiKey = anthropicKey,
            Model = configuration["Anthropic:Model"] ?? "claude-haiku-4-5",
            JudgeModel = configuration["Anthropic:JudgeModel"] ?? "claude-sonnet-5",
        };

        return (voyage, anthropic);
    }

    [Fact]
    public async Task AskAsync_Answers_With_A_Citation_Pointing_To_The_Right_Document()
    {
        var options = LoadOptionsOrNull();
        if (options is null)
        {
            return;
        }

        using var httpClient = new HttpClient();
        var embeddingClient = new VoyageEmbeddingClient(new SingleClientFactory(httpClient), Options.Create(options.Value.Voyage));
        var searchService = new DocumentSearchService(embeddingClient);
        var anthropicClient = new AnthropicClient { ApiKey = options.Value.Anthropic.ApiKey };
        var ragService = new RagAnswerService(anthropicClient, searchService, Options.Create(options.Value.Anthropic));

        var response = await ragService.AskAsync("what happens if my order arrives damaged?", topK: 2, CancellationToken.None);

        Assert.NotEmpty(response.Answer);
        Assert.Contains(response.SourceDocuments, title => title == "Damaged item policy");
        Assert.Contains(response.Citations, c => c.DocumentTitle == "Damaged item policy");
    }

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
