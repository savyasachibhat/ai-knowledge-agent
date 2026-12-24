namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 4 - splits a longer document into smaller pieces before embedding. Embedding
/// (and the LLM reading retrieved chunks later) works better over focused paragraphs than
/// one giant block of text. Pure, deterministic, no API call - fully unit-testable.
/// </summary>
public static class DocumentChunker
{
    public const int DefaultMaxChunkLength = 500;

    public static IReadOnlyList<string> Chunk(string text, int maxChunkLength = DefaultMaxChunkLength)
    {
        var paragraphs = text
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var chunks = new List<string>();
        foreach (var paragraph in paragraphs)
        {
            if (paragraph.Length <= maxChunkLength)
            {
                chunks.Add(paragraph);
                continue;
            }

            // Fallback for a paragraph longer than the limit: fixed-size windows. Not
            // sentence-aware, but good enough for a portfolio-scale demo - a real system
            // would split on sentence boundaries instead of a hard character cut.
            for (var i = 0; i < paragraph.Length; i += maxChunkLength)
            {
                chunks.Add(paragraph.Substring(i, Math.Min(maxChunkLength, paragraph.Length - i)));
            }
        }

        return chunks;
    }
}
