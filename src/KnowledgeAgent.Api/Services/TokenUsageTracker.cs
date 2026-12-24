using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 7 (full scope) - tracks cumulative token usage and estimated spend across every
/// Anthropic call this process makes, and can enforce a hard budget cap. In-memory and
/// per-process only (resets on restart) - good enough for a portfolio demo, not a production
/// billing system; a real one would persist this centrally across instances.
/// </summary>
public sealed class TokenUsageTracker
{
    // Claude Haiku 4.5 pricing (this portfolio's default model): $1/1M input tokens,
    // $5/1M output tokens. Cache reads/writes are tracked separately but not separately
    // priced here - a real system would use Anthropic's distinct cache pricing tiers.
    private const decimal InputPricePerMillion = 1.00m;
    private const decimal OutputPricePerMillion = 5.00m;

    private readonly Lock _lock = new();
    private readonly decimal? _budgetUsd;

    private long _totalInputTokens;
    private long _totalOutputTokens;
    private long _totalCacheReadTokens;
    private long _totalCacheCreationTokens;

    public TokenUsageTracker(IOptions<AnthropicOptions> options)
    {
        _budgetUsd = options.Value.BudgetUsd;
    }

    public void Record(long inputTokens, long outputTokens, long cacheReadTokens = 0, long cacheCreationTokens = 0)
    {
        lock (_lock)
        {
            _totalInputTokens += inputTokens;
            _totalOutputTokens += outputTokens;
            _totalCacheReadTokens += cacheReadTokens;
            _totalCacheCreationTokens += cacheCreationTokens;
        }
    }

    public TokenUsageSnapshot GetSnapshot()
    {
        lock (_lock)
        {
            var estimatedCost = (_totalInputTokens / 1_000_000m) * InputPricePerMillion
                + (_totalOutputTokens / 1_000_000m) * OutputPricePerMillion;

            return new TokenUsageSnapshot(
                _totalInputTokens,
                _totalOutputTokens,
                _totalCacheReadTokens,
                _totalCacheCreationTokens,
                Math.Round(estimatedCost, 4),
                _budgetUsd);
        }
    }

    /// <summary>Called before making a paid call - throws rather than spending past the configured cap.</summary>
    public void ThrowIfBudgetExceeded()
    {
        if (_budgetUsd is null)
        {
            return;
        }

        var snapshot = GetSnapshot();
        if (snapshot.EstimatedCostUsd >= _budgetUsd.Value)
        {
            throw new TokenBudgetExceededException(snapshot.EstimatedCostUsd, _budgetUsd.Value);
        }
    }
}

public sealed record TokenUsageSnapshot(
    long TotalInputTokens,
    long TotalOutputTokens,
    long TotalCacheReadTokens,
    long TotalCacheCreationTokens,
    decimal EstimatedCostUsd,
    decimal? BudgetUsd);

public sealed class TokenBudgetExceededException(decimal currentCostUsd, decimal budgetUsd)
    : Exception($"Estimated spend (${currentCostUsd}) has reached the configured budget (${budgetUsd}). No further Anthropic calls will be made until the budget is raised.")
{
    public decimal CurrentCostUsd { get; } = currentCostUsd;
    public decimal BudgetUsd { get; } = budgetUsd;
}
