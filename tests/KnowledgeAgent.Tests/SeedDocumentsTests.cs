using KnowledgeAgent.Api.Data;
using Xunit;

namespace KnowledgeAgent.Tests;

public class SeedDocumentsTests
{
    [Fact]
    public void All_Documents_Have_A_Title_And_Nonempty_Text()
    {
        Assert.NotEmpty(SeedDocuments.All);

        foreach (var (title, text) in SeedDocuments.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.False(string.IsNullOrWhiteSpace(text));
        }
    }

    [Fact]
    public void Titles_Are_Unique()
    {
        var titles = SeedDocuments.All.Select(d => d.Title).ToList();

        Assert.Equal(titles.Count, titles.Distinct().Count());
    }
}
