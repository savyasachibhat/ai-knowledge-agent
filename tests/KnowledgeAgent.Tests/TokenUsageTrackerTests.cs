using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.Extensions.Options;
using Xunit;

namespace KnowledgeAgent.Tests;

public class TokenUsageTrackerTests
{
    [Fact]
    public void GetSnapshot_AccumulatesUsageAcrossMultipleRecordCalls()
    {
        var tracker = new TokenUsageTracker(Options.Create(new AnthropicOptions { ApiKey = "test" }));

        tracker.Record(inputTokens: 1000, outputTokens: 500);
        tracker.Record(inputTokens: 2000, outputTokens: 1000, cacheReadTokens: 800, cacheCreationTokens: 50);

        var snapshot = tracker.GetSnapshot();

        Assert.Equal(3000, snapshot.TotalInputTokens);
        Assert.Equal(1500, snapshot.TotalOutputTokens);
        Assert.Equal(800, snapshot.TotalCacheReadTokens);
        Assert.Equal(50, snapshot.TotalCacheCreationTokens);
    }

    [Fact]
    public void ThrowIfBudgetExceeded_DoesNotThrow_WhenNoBudgetConfigured()
    {
        var tracker = new TokenUsageTracker(Options.Create(new AnthropicOptions { ApiKey = "test", BudgetUsd = null }));

        tracker.Record(inputTokens: 1_000_000_000, outputTokens: 1_000_000_000);

        tracker.ThrowIfBudgetExceeded();
    }

    [Fact]
    public void ThrowIfBudgetExceeded_Throws_OnceEstimatedCostReachesTheBudget()
    {
        var tracker = new TokenUsageTracker(Options.Create(new AnthropicOptions { ApiKey = "test", BudgetUsd = 0.01m }));

        // Haiku pricing here: $1/1M input + $5/1M output. 10,000 output tokens = $0.05, well
        // past a $0.01 cap.
        tracker.Record(inputTokens: 0, outputTokens: 10_000);

        var ex = Assert.Throws<TokenBudgetExceededException>(() => tracker.ThrowIfBudgetExceeded());
        Assert.Equal(0.01m, ex.BudgetUsd);
    }
}
