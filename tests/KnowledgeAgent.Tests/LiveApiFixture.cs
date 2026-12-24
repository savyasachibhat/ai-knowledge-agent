using Anthropic;
using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Tests;

/// <summary>
/// Shared across every test in the "Live API tests" collection so the seed documents are
/// embedded via Voyage AI exactly once per test run instead of once per test class. Without
/// this, each of DocumentSearchServiceTests/RagAnswerServiceTests/AgentServiceTests built its
/// own DocumentSearchService and re-seeded all 10 documents independently - 3 separate seed
/// calls plus 3 search calls (6 total) easily exceeds Voyage's 3-RPM-without-a-card limit even
/// with the collection running sequentially. Sharing one instance drops that to 1 seed + 3
/// searches (4 calls) - found to still matter by running the suite and watching it fail
/// otherwise, not assumed to be enough in theory.
/// </summary>
public sealed class LiveApiFixture : IDisposable
{
    private readonly HttpClient _httpClient = new();

    public bool HasVoyageKey { get; }
    public bool HasAnthropicKey { get; }
    public DocumentSearchService SearchService { get; }
    public AnthropicClient? AnthropicClient { get; }
    public AnthropicOptions? AnthropicOptions { get; }
    public TokenUsageTracker TokenUsageTracker { get; }

    public LiveApiFixture()
    {
        var configuration = new ConfigurationBuilder()
            .AddUserSecrets<LiveApiFixture>()
            .Build();

        var voyageKey = configuration["VoyageAi:ApiKey"];
        HasVoyageKey = !string.IsNullOrEmpty(voyageKey);

        var voyageOptions = new VoyageOptions
        {
            ApiKey = voyageKey ?? "",
            BaseUrl = configuration["VoyageAi:BaseUrl"] ?? "https://api.voyageai.com/v1",
            Model = configuration["VoyageAi:Model"] ?? "voyage-4-lite",
            OutputDimension = int.TryParse(configuration["VoyageAi:OutputDimension"], out var dim) ? dim : 512,
        };

        var embeddingClient = new VoyageEmbeddingClient(new SingleClientFactory(_httpClient), Options.Create(voyageOptions));
        SearchService = new DocumentSearchService(embeddingClient);

        var anthropicKey = configuration["Anthropic:ApiKey"];
        HasAnthropicKey = !string.IsNullOrEmpty(anthropicKey);
        if (HasAnthropicKey)
        {
            AnthropicOptions = new AnthropicOptions
            {
                ApiKey = anthropicKey!,
                Model = configuration["Anthropic:Model"] ?? "claude-haiku-4-5",
                JudgeModel = configuration["Anthropic:JudgeModel"] ?? "claude-sonnet-5",
            };
            AnthropicClient = new AnthropicClient { ApiKey = anthropicKey! };
        }

        TokenUsageTracker = new TokenUsageTracker(Options.Create(AnthropicOptions ?? new AnthropicOptions { ApiKey = "" }));
    }

    public void Dispose() => _httpClient.Dispose();

    private sealed class SingleClientFactory(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }
}
