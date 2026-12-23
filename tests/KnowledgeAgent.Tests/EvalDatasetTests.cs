using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Services;
using Xunit;

namespace KnowledgeAgent.Tests;

public class EvalDatasetTests
{
    [Fact]
    public void Dataset_Has_Three_Variants_And_Four_TestCases()
    {
        Assert.Equal(3, EvalDataset.Variants.Count);
        Assert.Equal(4, EvalDataset.TestCases.Count);
    }

    [Theory]
    [InlineData("Returns are accepted within 7 days under our Easy Returns policy.", true)]
    [InlineData("You can return it within 7 DAYS of delivery.", true)] // case-insensitive
    [InlineData("We don't really have a return policy, sorry.", false)]
    public void PassesDeterministicCheck_Matches_Expected_Phrases_CaseInsensitively(string reply, bool expected)
    {
        var testCase = EvalDataset.TestCases.Single(t => t.Name == "ReturnPolicy");

        var result = EvalDataset.PassesDeterministicCheck(reply, testCase);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void PassesDeterministicCheck_Passes_If_Any_Expected_Phrase_Present()
    {
        var testCase = new EvalTestCase("Sample", "irrelevant", ["phrase one", "phrase two"]);

        Assert.True(EvalDataset.PassesDeterministicCheck("...contains phrase two somewhere...", testCase));
        Assert.False(EvalDataset.PassesDeterministicCheck("...contains neither...", testCase));
    }
}
