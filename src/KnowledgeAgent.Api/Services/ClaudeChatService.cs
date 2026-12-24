using System.Runtime.CompilerServices;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

public sealed class ClaudeChatService
{
    private readonly AnthropicClient _client;
    private readonly string _model;
    private readonly string _fallbackModel;
    private readonly ILogger<ClaudeChatService> _logger;
    private readonly TokenUsageTracker _tokenUsageTracker;

    public ClaudeChatService(
        AnthropicClient client,
        IOptions<AnthropicOptions> options,
        ILogger<ClaudeChatService> logger,
        TokenUsageTracker tokenUsageTracker)
    {
        _client = client;
        _model = options.Value.Model;
        _fallbackModel = options.Value.FallbackModel;
        _logger = logger;
        _tokenUsageTracker = tokenUsageTracker;
    }

    /// <summary>
    /// Milestone 7 (full scope) - tries the primary model first; on a 5xx/overloaded or
    /// rate-limit error, retries once against the fallback model. The actual network call is
    /// passed in as a delegate rather than hardcoded, specifically so this branching logic is
    /// unit-testable without needing to force a real Anthropic outage (see
    /// ClaudeChatServiceFallbackTests, which injects a fake call that throws then succeeds).
    /// </summary>
    public async Task<(Message Response, string ModelUsed)> CreateWithFallbackAsync(
        Func<string, CancellationToken, Task<Message>> callWithModel,
        CancellationToken cancellationToken)
    {
        try
        {
            var response = await callWithModel(_model, cancellationToken);
            return (response, _model);
        }
        catch (Exception ex) when (ex is Anthropic5xxException or AnthropicRateLimitException)
        {
            _logger.LogWarning(
                ex,
                "Primary model {PrimaryModel} failed ({ExceptionType}); retrying once with fallback model {FallbackModel}",
                _model,
                ex.GetType().Name,
                _fallbackModel);

            var response = await callWithModel(_fallbackModel, cancellationToken);
            return (response, _fallbackModel);
        }
    }

    public async Task<ChatResponse> CompleteAsync(ChatRequest request, CancellationToken cancellationToken)
    {
        _tokenUsageTracker.ThrowIfBudgetExceeded();

        var (response, modelUsed) = await CreateWithFallbackAsync(
            (model, ct) => _client.Messages.Create(BuildChatParams(request, model), ct),
            cancellationToken);

        _tokenUsageTracker.Record(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.Usage.CacheReadInputTokens ?? 0,
            response.Usage.CacheCreationInputTokens ?? 0);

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
                modelUsed,
                Refused: true);
        }

        var reply = response.Content
            .Select(block => block.Value)
            .OfType<TextBlock>()
            .FirstOrDefault()?.Text ?? string.Empty;

        return new ChatResponse(reply, response.Usage.InputTokens, response.Usage.OutputTokens, modelUsed);
    }

    public async IAsyncEnumerable<string> StreamAsync(
        ChatRequest request,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // No fallback here, deliberately: if the primary model's stream fails partway
        // through, the caller has already seen some chunks - silently restarting against a
        // different model would mean the caller sees a corrupted mix of two answers. Fallback
        // is built for the non-streaming path only; see the README for this scoping note.
        _tokenUsageTracker.ThrowIfBudgetExceeded();

        var parameters = BuildChatParams(request, _model);

        long inputTokens = 0, outputTokens = 0, cacheReadTokens = 0, cacheCreationTokens = 0;

        await foreach (var streamEvent in _client.Messages.CreateStreaming(parameters).WithCancellation(cancellationToken))
        {
            if (streamEvent.TryPickContentBlockDelta(out var delta) && delta.Delta.TryPickText(out var text))
            {
                yield return text.Text;
            }
            else if (streamEvent.TryPickStart(out var start))
            {
                inputTokens = start.Message.Usage.InputTokens;
                cacheReadTokens = start.Message.Usage.CacheReadInputTokens ?? 0;
                cacheCreationTokens = start.Message.Usage.CacheCreationInputTokens ?? 0;
            }
            else if (streamEvent.TryPickDelta(out var delta2))
            {
                outputTokens = delta2.Usage.OutputTokens;
            }
        }

        _tokenUsageTracker.Record(inputTokens, outputTokens, cacheReadTokens, cacheCreationTokens);
    }

    private MessageCreateParams BuildChatParams(ChatRequest request, string model)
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
                Model = model,
                MaxTokens = 1024,
                System = request.SystemPrompt,
                Messages = [new UserMessageParam { Content = request.Message }],
            };
        }

        return new MessageCreateParams
        {
            Model = model,
            MaxTokens = 1024,
            Messages = [new UserMessageParam { Content = request.Message }],
        };
    }

    public async Task<SupportTicketSummary?> ExtractSupportTicketAsync(string rawText, CancellationToken cancellationToken)
    {
        _tokenUsageTracker.ThrowIfBudgetExceeded();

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

        Task<Message> CallModel(string model, CancellationToken ct) => _client.Messages.Create(
            new MessageCreateParams
            {
                Model = model,
                MaxTokens = 1024,
                OutputConfig = new OutputConfig { Format = new JsonOutputFormat { Schema = schema } },
                Messages = [new UserMessageParam { Content = $"Extract the ticket details from this support message:\n\n{rawText}" }],
            },
            ct);

        var (response, _) = await CreateWithFallbackAsync(CallModel, cancellationToken);

        _tokenUsageTracker.Record(
            response.Usage.InputTokens,
            response.Usage.OutputTokens,
            response.Usage.CacheReadInputTokens ?? 0,
            response.Usage.CacheCreationInputTokens ?? 0);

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
