namespace KnowledgeAgent.Api.Options;

public sealed class VoyageOptions
{
    public const string SectionName = "VoyageAi";

    public required string ApiKey { get; init; }

    public string BaseUrl { get; init; } = "https://api.voyageai.com/v1";

    // voyage-4-lite is Voyage's cheapest tier ($0.02/M tokens, 200M free) - see
    // ROADMAP.md's cost-discipline notes for why cheap-by-default applies here too.
    public string Model { get; init; } = "voyage-4-lite";

    // One of Voyage's supported output sizes (2048/1024/512/256 for this model family) -
    // 512 keeps vectors small and fast to compare for a seed set this size.
    public int OutputDimension { get; init; } = 512;
}
