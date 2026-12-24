using Anthropic;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 4 - RAG (Retrieval-Augmented Generation). Retrieves the top-K relevant chunks
/// (Milestone 3's embeddings search), then hands them to Claude as real document content
/// blocks with citations enabled - Claude's own structured citations feature, not just
/// asking the model to self-report its sources in free text. See the README's "LLM vs
/// embedding model" note: this class is the half of RAG that needs the LLM; DocumentSearchService
/// is the half that doesn't.
/// </summary>
public sealed class RagAnswerService
{
    private readonly AnthropicClient _client;
    private readonly DocumentSearchService _searchService;
    private readonly string _model;
    private readonly TokenUsageTracker _tokenUsageTracker;

    public RagAnswerService(
        AnthropicClient client,
        DocumentSearchService searchService,
        IOptions<AnthropicOptions> options,
        TokenUsageTracker tokenUsageTracker)
    {
        _client = client;
        _searchService = searchService;
        _model = options.Value.Model;
        _tokenUsageTracker = tokenUsageTracker;
    }

    public async Task<RagAnswerResponse> AskAsync(string question, int topK, CancellationToken cancellationToken)
    {
        _tokenUsageTracker.ThrowIfBudgetExceeded();

        var searchResults = await _searchService.SearchAsync(question, topK, cancellationToken);

        var contentBlocks = new List<ContentBlockParam>();
        foreach (var result in searchResults)
        {
            contentBlocks.Add(new DocumentBlockParam
            {
                Source = new PlainTextSource(result.Text),
                Title = result.Title,
                Citations = new CitationsConfigParam { Enabled = true },
            });
        }
        contentBlocks.Add(new TextBlockParam { Text = question });

        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 500,
            Messages = [new UserMessageParam { Content = contentBlocks }],
        };

        var response = await _client.Messages.Create(parameters, cancellationToken);

        _tokenUsageTracker.Record(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.Usage.CacheReadInputTokens ?? 0,
            response.Usage.CacheCreationInputTokens ?? 0);

        var answerText = new System.Text.StringBuilder();
        var citations = new List<RagCitation>();

        foreach (var block in response.Content)
        {
            if (block.Value is not TextBlock textBlock)
            {
                continue;
            }

            answerText.Append(textBlock.Text);

            foreach (var citation in textBlock.Citations ?? [])
            {
                if (citation.Value is CitationCharLocation location)
                {
                    citations.Add(new RagCitation(location.DocumentTitle, location.CitedText));
                }
            }
        }

        return new RagAnswerResponse(
            answerText.ToString(),
            citations,
            searchResults.Select(r => r.Title).ToList());
    }
}
