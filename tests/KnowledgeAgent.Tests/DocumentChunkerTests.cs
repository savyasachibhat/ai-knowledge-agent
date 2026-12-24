using KnowledgeAgent.Api.Services;
using Xunit;

namespace KnowledgeAgent.Tests;

public class DocumentChunkerTests
{
    [Fact]
    public void Chunk_Keeps_Short_Paragraphs_As_Single_Chunks()
    {
        var text = "First paragraph.\n\nSecond paragraph.";

        var chunks = DocumentChunker.Chunk(text);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("First paragraph.", chunks[0]);
        Assert.Equal("Second paragraph.", chunks[1]);
    }

    [Fact]
    public void Chunk_Splits_A_Paragraph_Longer_Than_The_Limit_Into_Fixed_Size_Windows()
    {
        var longParagraph = new string('a', 1200);

        var chunks = DocumentChunker.Chunk(longParagraph, maxChunkLength: 500);

        Assert.Equal(3, chunks.Count);
        Assert.Equal(500, chunks[0].Length);
        Assert.Equal(500, chunks[1].Length);
        Assert.Equal(200, chunks[2].Length);
    }

    [Fact]
    public void Chunk_Ignores_Blank_Lines_Between_Paragraphs()
    {
        var text = "Alpha paragraph.\n\n\n\nBeta paragraph.";

        var chunks = DocumentChunker.Chunk(text);

        Assert.Equal(2, chunks.Count);
        Assert.Equal("Alpha paragraph.", chunks[0]);
        Assert.Equal("Beta paragraph.", chunks[1]);
    }
}
