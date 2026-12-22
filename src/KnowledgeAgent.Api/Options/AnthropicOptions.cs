namespace KnowledgeAgent.Api.Options;

public sealed class AnthropicOptions
{
    public const string SectionName = "Anthropic";

    public required string ApiKey { get; init; }

    public string Model { get; init; } = "claude-haiku-4-5";
}
