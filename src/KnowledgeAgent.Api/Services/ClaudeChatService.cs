using System.Runtime.CompilerServices;
using System.Text.Json;
using Anthropic;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

public sealed class ClaudeChatService
{
    private readonly AnthropicClient _client;
    private readonly string _model;

    public ClaudeChatService(AnthropicClient client, IOptions<AnthropicOptions> options)
    {
        _client = client;
        _model = options.Value.Model;
    }

    public async Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        var parameters = BuildChatParams(request);

        var response = await _client.Messages.Create(parameters, cancellationToken);

        // Milestone 7 (safety): a refusal is a successful HTTP call with an empty or partial
        // reply, not an exception - callers need to see that explicitly rather than getting
        // back an empty string that looks like a normal (if unhelpful) answer.
        if (response.StopReason == StopReason.Refusal)
        {
            var explanation = response.StopDetails?.Explanation;
            return new ChatResponse(
                explanation ?? "Claude declined to answer this request.",
                response.Usage.InputTokens,
                response.Usage.OutputTokens,
                _model,
                Refused: true);
        }

        var reply = response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .FirstOrDefault()?.Text ?? string.Empty;

        return new ChatResponse(reply, response.Usage.InputTokens, response.Usage.OutputTokens, _model);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var parameters = BuildChatParams(request);

        await foreach (var streamEvent in _client.Messages.CreateStreaming(parameters).WithCancellation(cancellationToken))
        {
            if (streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var text))
            {
                yield return text.Text;
            }
        }
    }

    private MessageCreateParams BuildChatParams(ChatRequest request)
    {
        // Found live, with a real key: setting System = null! (as this used to) serializes
        // as "system": null in the request body, which the real API rejects with
        // "system: Input should be a valid array" - the earlier assumption that an explicit
        // null was equivalent to omitting the field was never actually tested until now, and
        // was wrong. System is init-only, so the fix is two separate initializers rather than
        // a post-construction conditional assignment.
        if (request.SystemPrompt is not null)
        {
            return new MessageCreateParams
            {
                Model = _model,
                MaxTokens = 1024,
                System = request.SystemPrompt,
                Messages = [new UserMessageParam { Content = request.Message }],
            };
        }

        return new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 1024,
            Messages = [new UserMessageParam { Content = request.Message }],
        };
    }

    public async Task<SupportTicketSummary?> ExtractSupportTicketAsync(string rawText, CancellationToken cancellationToken)
    {
        var schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(new
            {
                customerName = new { type = "string" },
                issueCategory = new { type = "string", @enum = new[] { "billing", "technical", "account", "other" } },
                priority = new { type = "string", @enum = new[] { "low", "medium", "high" } },
                summary = new { type = "string" },
            }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "customerName", "issueCategory", "priority", "summary" }),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        };

        var parameters = new MessageCreateParams
        {
            Model = _model,
            MaxTokens = 1024,
            OutputConfig = new OutputConfig
            {
                Format = new JsonOutputFormat { Schema = schema },
            },
            Messages =
            [
                new UserMessageParam
                {
                    Content = $"Extract the ticket details from this support message:\n\n{rawText}",
                },
            ],
        };

        var response = await _client.Messages.Create(parameters, cancellationToken);

        var json = response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .FirstOrDefault()?.Text;

        if (json is null)
        {
            return null;
        }

        return JsonSerializer.Deserialize<SupportTicketSummary>(
            json,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }
}
