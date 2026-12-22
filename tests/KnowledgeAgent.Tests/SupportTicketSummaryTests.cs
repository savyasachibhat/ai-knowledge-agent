using System.Text.Json;
using KnowledgeAgent.Api.Contracts;
using Xunit;

namespace KnowledgeAgent.Tests;

public class SupportTicketSummaryTests
{
    // Claude's structured-output responses come back as camelCase JSON (matching the
    // schema we send); this confirms the same deserialization options the service uses
    // actually bind onto the PascalCase C# record properties.
    [Fact]
    public void Deserializes_CamelCase_Json_Into_Record()
    {
        const string json = """
            {
                "customerName": "Priya Sharma",
                "issueCategory": "billing",
                "priority": "high",
                "summary": "Double-charged for the annual plan renewal."
            }
            """;

        var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        var result = JsonSerializer.Deserialize<SupportTicketSummary>(json, options);

        Assert.NotNull(result);
        Assert.Equal("Priya Sharma", result!.CustomerName);
        Assert.Equal("billing", result.IssueCategory);
        Assert.Equal("high", result.Priority);
        Assert.Equal("Double-charged for the annual plan renewal.", result.Summary);
    }
}
