namespace KnowledgeAgent.Api.Contracts;

public sealed record PromptVariant(string Name, string SystemPrompt);

public sealed record EvalTestCase(string Name, string Question, string[] ExpectedPhrases);

public sealed record EvalResult(
    string VariantName,
    string TestCaseName,
    string Reply,
    bool DeterministicPass,
    int? JudgeScore,
    string? JudgeRationale,
    long InputTokens,
    long OutputTokens,
    long LatencyMs,
    long CacheReadInputTokens = 0,
    long CacheCreationInputTokens = 0);

public sealed record VariantSummary(
    string VariantName,
    int TotalCases,
    int DeterministicPassCount,
    double AverageJudgeScore);

public sealed record EvalRunResponse(IReadOnlyList<EvalResult> Results, IReadOnlyList<VariantSummary> Summaries);

public sealed record JudgeVerdict(int Score, string Rationale);
