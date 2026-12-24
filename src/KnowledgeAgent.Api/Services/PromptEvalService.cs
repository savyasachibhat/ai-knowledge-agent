using System.Diagnostics;
using System.Text.Json;
using Anthropic;
using Anthropic.Exceptions;
using Anthropic.Models.Messages;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 2 - prompt engineering &amp; evaluation. Runs every (prompt variant, test case)
/// pair against the cheap candidate model, scores it two ways (a deterministic fact-presence
/// check, and an LLM-as-judge pass on the stronger judge model), and reports both so the
/// comparison between prompt variants isn't just vibes.
/// </summary>
public sealed class PromptEvalService
{
    private readonly AnthropicClient _client;
    private readonly string _candidateModel;
    private readonly string _judgeModel;
    private readonly ILogger<PromptEvalService> _logger;

    public PromptEvalService(AnthropicClient client, IOptions<AnthropicOptions> options, ILogger<PromptEvalService> logger)
    {
        _client = client;
        _candidateModel = options.Value.Model;
        _judgeModel = options.Value.JudgeModel;
        _logger = logger;
    }

    public async Task<EvalRunResponse> RunAsync(CancellationToken cancellationToken)
    {
        var results = new List<EvalResult>();

        foreach (var variant in EvalDataset.Variants)
        {
            foreach (var testCase in EvalDataset.TestCases)
            {
                results.Add(await RunOneAsync(variant, testCase, cancellationToken));
            }
        }

        var summaries = results
            .GroupBy(r => r.VariantName)
            .Select(group => new VariantSummary(
                VariantName: group.Key,
                TotalCases: group.Count(),
                DeterministicPassCount: group.Count(r => r.DeterministicPass),
                AverageJudgeScore: group.Any(r => r.JudgeScore is not null)
                    ? group.Where(r => r.JudgeScore is not null).Average(r => r.JudgeScore!.Value)
                    : 0))
            .ToList();

        return new EvalRunResponse(results, summaries);
    }

    private async Task<EvalResult> RunOneAsync(PromptVariant variant, EvalTestCase testCase, CancellationToken cancellationToken)
    {
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var candidateParams = new MessageCreateParams
            {
                Model = _candidateModel,
                MaxTokens = 300,
                System = variant.SystemPrompt,
                Messages = [new UserMessageParam { Content = testCase.Question }],
            };

            var candidateResponse = await _client.Messages.Create(candidateParams, cancellationToken);
            var reply = candidateResponse.Content
                .Select(block => block.Value)
                .OfType<TextBlock>()
                .FirstOrDefault()?.Text ?? string.Empty;

            stopwatch.Stop();

            var deterministicPass = EvalDataset.PassesDeterministicCheck(reply, testCase);
            var verdict = await JudgeAsync(testCase, reply, cancellationToken);

            return new EvalResult(
                variant.Name,
                testCase.Name,
                reply,
                deterministicPass,
                verdict?.Score,
                verdict?.Rationale,
                candidateResponse.Usage.InputTokens,
                candidateResponse.Usage.OutputTokens,
                stopwatch.ElapsedMilliseconds);
        }
        catch (AnthropicApiException ex)
        {
            stopwatch.Stop();
            // Expected on this machine until a funded API key exists - recorded rather than
            // thrown, so one failed pair doesn't take down the rest of the eval run.
            return new EvalResult(
                variant.Name,
                testCase.Name,
                $"[call failed: {ex.Message}]",
                DeterministicPass: false,
                JudgeScore: null,
                JudgeRationale: null,
                InputTokens: 0,
                OutputTokens: 0,
                stopwatch.ElapsedMilliseconds);
        }
    }

    private async Task<JudgeVerdict?> JudgeAsync(EvalTestCase testCase, string reply, CancellationToken cancellationToken)
    {
        // Found live, with a real key: Claude's structured-output feature does not support
        // numeric constraints (minimum/maximum) on schema properties - the C# SDK doesn't
        // auto-strip them the way the Python/TypeScript SDKs do, so the API rejected this
        // schema outright with "For 'integer' type, properties maximum, minimum are not
        // supported" (a 400, caught by the try/catch below and silently returning null until
        // this got investigated). The 1-5 range is enforced by the prompt instructions
        // instead, not the schema.
        var schema = new Dictionary<string, JsonElement>
        {
            ["type"] = JsonSerializer.SerializeToElement("object"),
            ["properties"] = JsonSerializer.SerializeToElement(new
            {
                score = new { type = "integer" },
                rationale = new { type = "string" },
            }),
            ["required"] = JsonSerializer.SerializeToElement(new[] { "score", "rationale" }),
            ["additionalProperties"] = JsonSerializer.SerializeToElement(false),
        };

        var expectedFacts = string.Join(" OR ", testCase.ExpectedPhrases);
        var judgePrompt =
            $"You are grading a customer support reply for an eval harness. " +
            $"Question asked: \"{testCase.Question}\"\n" +
            $"At least one of these facts should appear if relevant: {expectedFacts}\n" +
            $"Reply to grade: \"{reply}\"\n\n" +
            "Score 1-5 on how well the reply answers the question and includes the expected facts " +
            "(5 = accurate, complete, and well-written; 1 = wrong or missing the key facts). " +
            "Give a one-sentence rationale.";

        var judgeParams = new MessageCreateParams
        {
            Model = _judgeModel,
            MaxTokens = 300,
            OutputConfig = new OutputConfig { Format = new JsonOutputFormat { Schema = schema } },
            Messages = [new UserMessageParam { Content = judgePrompt }],
        };

        try
        {
            var judgeResponse = await _client.Messages.Create(judgeParams, cancellationToken);
            var json = judgeResponse.Content
                .Select(block => block.Value)
                .OfType<TextBlock>()
                .FirstOrDefault()?.Text;

            return json is null
                ? null
                : JsonSerializer.Deserialize<JudgeVerdict>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }
        catch (AnthropicApiException ex)
        {
            // Logged, not swallowed silently - a silent null here is exactly what hid the
            // unsupported-schema-constraint bug above until it got investigated by hand.
            _logger.LogWarning(ex, "Judge call failed for test case {TestCase}: {Message}", testCase.Name, ex.Message);
            return null;
        }
    }
}
