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
}
