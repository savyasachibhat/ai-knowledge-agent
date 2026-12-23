using KnowledgeAgent.Api.Contracts;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Fixed prompt variants and test cases for Milestone 2 (prompt engineering &amp; evaluation).
/// All three variants share the same policy facts so the deterministic check (did the reply
/// actually mention the right fact?) is a fair comparison, not a test of who has better information.
/// </summary>
public static class EvalDataset
{
    private const string PolicyFacts =
        "Company policy facts: returns are accepted within 7 days of delivery under the " +
        "'Easy Returns' policy. Refunds are processed within 5-7 business days of the return " +
        "being received. Replacement requests for damaged items are handled within 48 hours " +
        "under the 'Damage Protection' policy.";

    public static readonly IReadOnlyList<PromptVariant> Variants =
    [
        new PromptVariant(
            "Baseline",
            $"You are a customer support assistant. {PolicyFacts}"),
        new PromptVariant(
            "Structured",
            $"You are a customer support assistant for an Indian e-commerce company. {PolicyFacts} " +
            "Always state the specific policy name and number of days when it's relevant. Be concise - 2-3 sentences."),
        new PromptVariant(
            "Empathetic",
            $"You are a warm, empathetic customer support assistant for an Indian e-commerce company. {PolicyFacts} " +
            "Briefly acknowledge the customer's concern before answering, then give a clear, concise answer that " +
            "includes the specific policy name and number of days when it's relevant."),
    ];

    public static readonly IReadOnlyList<EvalTestCase> TestCases =
    [
        new EvalTestCase("ReturnPolicy", "What is your return policy?", ["7 day", "Easy Returns"]),
        new EvalTestCase("DamagedItem", "My product arrived damaged, what do I do?", ["48 hour", "Damage Protection"]),
        new EvalTestCase("RefundTiming", "When will I get my refund?", ["5-7 business day", "5 to 7 business day"]),
        new EvalTestCase("LateReturn", "Can I return a product after 10 days of delivery?", ["7 day"]),
    ];

    /// <summary>
    /// Deterministic pass/fail: did the reply mention at least one of the expected phrases
    /// (case-insensitive)? This is intentionally a coarse fact-presence check, not a claim
    /// that the reply is well-written - that's what the LLM-as-judge pass is for.
    /// </summary>
    public static bool PassesDeterministicCheck(string reply, EvalTestCase testCase)
    {
        return testCase.ExpectedPhrases.Any(phrase =>
            reply.Contains(phrase, StringComparison.OrdinalIgnoreCase));
    }
}
