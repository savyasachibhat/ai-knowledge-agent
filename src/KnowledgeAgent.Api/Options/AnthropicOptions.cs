namespace KnowledgeAgent.Api.Options;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    public required string ApiKey { get; init; }

    public string Model { get; init; } = "claude-haiku-4-5";

    /// <summary>
    /// Used only by the Milestone 2 eval harness's LLM-as-judge pass, where comparing a
    /// cheap model's answers against a stronger judge is deliberately the point.
    /// </summary>
    public string JudgeModel { get; init; } = "claude-sonnet-5";

    /// <summary>
    /// Milestone 7 (full scope) - if the primary model call fails with a 5xx/overloaded or
    /// rate-limit error, ClaudeChatService retries once against this model instead. A
    /// stronger model than the default is the deliberate choice here: fallback is about
    /// *availability*, not cost - for the one request that's failing, reliability matters
    /// more than staying on the cheapest tier.
    /// </summary>
    public string FallbackModel { get; init; } = "claude-sonnet-5";

    /// <summary>
    /// Milestone 7 (full scope) - an optional hard cap, in US dollars, on cumulative
    /// estimated spend for this process's lifetime. Left unset (null) by default - set via
    /// user-secrets/environment, not appsettings.json, since an empty-string value from JSON
    /// binding to a nullable decimal throws rather than binding to null.
    /// </summary>
    public decimal? BudgetUsd { get; init; }
}
