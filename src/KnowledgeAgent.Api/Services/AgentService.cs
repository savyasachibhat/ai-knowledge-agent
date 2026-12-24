using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Data;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 5 - tool/function calling &amp; agents. No Semantic Kernel plugin layer here: a
/// NuGet search turned up no official Microsoft.SemanticKernel.Connectors.Anthropic package
/// (only unrelated Microsoft.Agents.AI.Anthropic / Microsoft.KernelMemory.AI.Anthropic, different
/// frameworks), so per ROADMAP.md's verify-or-fall-back rule this goes straight to Claude's
/// native tool_use feature via the Anthropic SDK - the same SDK already proven across
/// Milestones 1-4, rather than a thin/unofficial community connector. Claude decides, turn by
/// turn, whether it needs to call search_documents or list_documents before answering; this
/// class runs the loop: send messages -> if Claude asks for a tool, run it locally and feed the
/// result back -> repeat until Claude gives a final text answer or the iteration cap is hit.
/// </summary>
public sealed class AgentService
{
    private const int MaxIterations = 5;

    private readonly AnthropicClient _client;
    private readonly DocumentSearchService _searchService;
    private readonly string _model;
    private readonly TokenUsageTracker _tokenUsageTracker;

    public AgentService(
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

    private static readonly Tool SearchDocumentsTool = new()
    {
        Name = "search_documents",
        Description = "Semantically searches the company's policy knowledge base (returns, refunds, damage, shipping, payments, warranty, loyalty, bulk discounts, support hours, cancellation, and any other uploaded policy documents). Use this before answering any question about company policy - do not guess.",
        InputSchema = new InputSchema
        {
            Type = JsonSerializer.SerializeToElement("object"),
            Properties = new Dictionary<string, JsonElement>
            {
                ["query"] = JsonSerializer.SerializeToElement(new { type = "string", description = "The question or topic to search for, in plain language." }),
                ["topK"] = JsonSerializer.SerializeToElement(new { type = "integer", description = "How many matching documents to return. Defaults to 3." }),
            },
            Required = ["query"],
        },
    };

    private static readonly Tool ListDocumentsTool = new()
    {
        Name = "list_documents",
        Description = "Lists the titles of every seed policy document in the knowledge base, with no search involved. Use this when asked what topics or documents exist, rather than to answer a specific question.",
        InputSchema = new InputSchema
        {
            Type = JsonSerializer.SerializeToElement("object"),
            Properties = new Dictionary<string, JsonElement>(),
            Required = [],
        },
    };

    private const string SystemPrompt =
        "You are a helpful support assistant for an Indian e-commerce company. " +
        "You have tools to search the company's policy knowledge base and to list what documents exist. " +
        "Always use search_documents to check the actual policy before answering a policy question - never guess at specifics like day counts or fees. " +
        "Give a concise, direct final answer once you have what you need.";

    public async Task<AgentAnswerResponse> AskAsync(string question, CancellationToken cancellationToken)
    {
        var messages = new List<MessageParam> { new UserMessageParam { Content = question } };
        var toolCalls = new List<AgentToolCall>();

        for (var iteration = 1; iteration <= MaxIterations; iteration++)
        {
            _tokenUsageTracker.ThrowIfBudgetExceeded();

            var parameters = new MessageCreateParams
            {
                Model = _model,
                MaxTokens = 500,
                System = SystemPrompt,
                Tools = [SearchDocumentsTool, ListDocumentsTool],
                Messages = messages,
            };

            var response = await _client.Messages.Create(parameters, cancellationToken);

            _tokenUsageTracker.Record(
                response.Usage.InputTokens,
                response.Usage.OutputTokens,
                response.Usage.CacheReadInputTokens ?? 0,
                response.Usage.CacheCreationInputTokens ?? 0);

            if (response.StopReason != StopReason.ToolUse)
            {
                var finalAnswer = ExtractText(response.Content);
                return new AgentAnswerResponse(finalAnswer, toolCalls, iteration, HitIterationLimit: false);
            }

            var assistantContent = new List<ContentBlockParam>();
            var toolResults = new List<ContentBlockParam>();

            foreach (var block in response.Content)
            {
                if (block.Value is TextBlock textBlock)
                {
                    assistantContent.Add(new TextBlockParam { Text = textBlock.Text });
                }
                else if (block.Value is ToolUseBlock toolUseBlock)
                {
                    assistantContent.Add(new ToolUseBlockParam
                    {
                        ID = toolUseBlock.ID,
                        Name = toolUseBlock.Name,
                        Input = toolUseBlock.Input,
                    });

                    var (resultText, inputSummary) = await ExecuteToolAsync(toolUseBlock, cancellationToken);
                    toolCalls.Add(new AgentToolCall(toolUseBlock.Name, inputSummary, resultText));
                    toolResults.Add(new ToolResultBlockParam(toolUseBlock.ID) { Content = resultText });
                }
            }

            messages.Add(new AssistantMessageParam(assistantContent));
            messages.Add(new UserMessageParam { Content = toolResults });
        }

        return new AgentAnswerResponse(
            "Reached the maximum number of tool-use steps without a final answer.",
            toolCalls,
            MaxIterations,
            HitIterationLimit: true);
    }

    private async Task<(string ResultText, string InputSummary)> ExecuteToolAsync(ToolUseBlock toolUseBlock, CancellationToken cancellationToken)
    {
        switch (toolUseBlock.Name)
        {
            case "search_documents":
            {
                var query = toolUseBlock.Input.TryGetValue("query", out var queryElement) ? queryElement.GetString() ?? "" : "";
                var topK = toolUseBlock.Input.TryGetValue("topK", out var topKElement) ? topKElement.GetInt32() : 3;

                var results = await _searchService.SearchAsync(query, topK, cancellationToken);
                var resultJson = JsonSerializer.Serialize(results.Select(r => new { r.Title, r.Text }));
                return (resultJson, $"query=\"{query}\", topK={topK}");
            }
            case "list_documents":
            {
                var titles = SeedDocuments.All.Select(d => d.Title);
                return (JsonSerializer.Serialize(titles), "(no input)");
            }
            default:
                return ($"Unknown tool: {toolUseBlock.Name}", "(unrecognized)");
        }
    }

    private static string ExtractText(IReadOnlyList<ContentBlock> content)
    {
        var text = new System.Text.StringBuilder();
        foreach (var block in content)
        {
            if (block.Value is TextBlock textBlock)
            {
                text.Append(textBlock.Text);
            }
        }
        return text.ToString();
    }
}
