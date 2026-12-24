using KnowledgeAgent.Api.Contracts;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Fixed prompt variants and test cases for Milestone 2 (prompt engineering &amp; evaluation).
/// All three variants share the same policy facts so the deterministic check (did the reply
/// actually mention the right fact?) is a fair comparison, not a test of who has better information.
/// </summary>
public static class EvalDataset
{
    // Milestone 7 (full scope, prompt caching): expanded well past the first attempt
    // specifically because the first attempt (a 3-sentence summary, then a 10-section
    // handbook) both came back with CacheCreationInputTokens of 0 - checked live, not
    // assumed. Anthropic's structured-output caching request still succeeds below its
    // minimum cacheable length (no error, it silently just doesn't cache), so the only way
    // to know a given prompt is long enough is to check the real Usage numbers after
    // increasing it, which is what happened here: the first expansion raised input tokens
    // from ~130 to ~650-690 and still didn't trigger caching, so this second expansion adds
    // a detailed FAQ section to push comfortably past whatever the real minimum is. All
    // facts here are still the same 10 used by Milestone 3/4's seed documents - reusing
    // established content and elaborating on it, not inventing new policy.
    private const string PolicyFacts =
        "Company policy handbook for customer support:\n\n" +
        "RETURNS: Returns are accepted within 7 days of delivery under the 'Easy Returns' policy. " +
        "The item must be unused, in its original packaging, with all tags attached. Returns " +
        "requested after the 7 day window cannot be accepted except in the case of a manufacturing defect.\n\n" +
        "REFUNDS: Refunds are processed within 5-7 business days of the returned item being received " +
        "at our warehouse, not from the day the return is requested. Refunds are issued back to the " +
        "original payment method - we cannot refund to a different card, account, or UPI ID.\n\n" +
        "DAMAGED ITEMS: If an item arrives damaged, replacement requests are handled within 48 hours " +
        "under the 'Damage Protection' policy. Photos of the damage are required at the time of " +
        "request so the claim can be verified without needing the item shipped back first.\n\n" +
        "SHIPPING: We currently ship to all states and union territories across India except for " +
        "select remote pin codes in Jammu & Kashmir and the northeastern states, where delivery " +
        "partners do not yet operate. Standard delivery takes 3-5 business days in metro areas and " +
        "5-9 business days elsewhere.\n\n" +
        "PAYMENTS: We accept UPI, major debit and credit cards, net banking, and Cash on Delivery " +
        "(COD) for orders under ₹5,000. COD carries a flat ₹49 handling fee, which is non-refundable " +
        "even if the order is later returned.\n\n" +
        "WARRANTY: Electronics items carry the original manufacturer's warranty, typically 1 year for " +
        "appliances and 2 years for premium electronics. Warranty claims are routed directly to the " +
        "manufacturer's service centre, not handled by us directly, though we can provide the original " +
        "invoice as proof of purchase if needed.\n\n" +
        "LOYALTY PROGRAMME: The Priya Rewards programme gives 1 point per ₹100 spent. 100 points can " +
        "be redeemed for ₹50 off a future order. Points expire 12 months after they are earned, and " +
        "expired points cannot be reinstated.\n\n" +
        "BULK ORDERS: Orders of 10 or more units of the same product qualify for a 5% bulk discount, " +
        "and 20 or more units qualify for 8%. Bulk discounts cannot be combined with other coupon " +
        "codes or ongoing sale pricing.\n\n" +
        "SUPPORT HOURS: Customer support is available Monday to Saturday, 9 AM to 8 PM IST, by chat " +
        "and phone. Email support is monitored 7 days a week with a 24-hour response target, though " +
        "response times may be longer during major sale events.\n\n" +
        "CANCELLATIONS: Orders can be cancelled free of charge any time before they are shipped. Once " +
        "an order has shipped, it can no longer be cancelled - it must be returned after delivery instead, " +
        "following the standard 7 day returns window above.\n\n" +
        "FREQUENTLY ASKED QUESTIONS:\n\n" +
        "Q: Can I return a gift I received without the original order confirmation?\n" +
        "A: Yes - a gift return still falls under the standard 7 day Easy Returns window counted from " +
        "the delivery date, not the purchase date. The original buyer's order number speeds up " +
        "verification, but support can usually look the order up with the recipient's name and address instead.\n\n" +
        "Q: What happens if a replacement under the Damage Protection policy also arrives damaged?\n" +
        "A: A second replacement is issued under the same 48 hour Damage Protection policy, no new " +
        "claim process required, and the case is flagged internally for a quality check on that batch.\n\n" +
        "Q: I paid with Cash on Delivery - how do I get my ₹49 handling fee back if I return the item?\n" +
        "A: The ₹49 COD handling fee is explicitly non-refundable even on a full return, since it covers " +
        "the cost of the delivery attempt itself rather than the product.\n\n" +
        "Q: Does the 1 year appliance warranty cover accidental damage, like a dropped blender?\n" +
        "A: No - manufacturer warranties (1 year for appliances, 2 years for premium electronics) cover " +
        "manufacturing defects only, not accidental damage, and claims go directly to the manufacturer's " +
        "service centre rather than through us.\n\n" +
        "Q: Can Priya Rewards points be transferred between two customer accounts?\n" +
        "A: No - points are tied to the earning account only, cannot be transferred, gifted, or merged " +
        "between accounts, and expire 12 months after being earned regardless of account activity.\n\n" +
        "Q: If I order 9 units instead of 10, do I get a partial bulk discount?\n" +
        "A: No - the 5% bulk discount only applies at 10 units or more, and the 8% tier only at 20 units " +
        "or more; there is no prorated discount for quantities just below a threshold.\n\n" +
        "Q: Can I cancel just part of a multi-item order after it has shipped?\n" +
        "A: No - once any part of an order has shipped, the whole order follows the post-shipment rules: " +
        "it must be returned after delivery rather than cancelled, even if other items in the same order " +
        "haven't shipped yet.\n\n" +
        "Q: Does the 3-5 business day metro shipping estimate include the day the order was placed?\n" +
        "A: No - the 3-5 business day (metro) or 5-9 business day (non-metro) estimate starts from the " +
        "day after the order is confirmed and payment is captured, not the order date itself.\n\n" +
        "Q: If I email support on a Sunday, will I get a reply the same day?\n" +
        "A: Not guaranteed - email is monitored 7 days a week with a 24-hour response target, but chat " +
        "and phone support are only staffed Monday to Saturday, 9 AM to 8 PM IST, so a Sunday email " +
        "may not be answered until the target window the next day.\n\n" +
        "Q: Can bulk order discounts be combined with Priya Rewards points redemption?\n" +
        "A: Yes - the 'cannot be combined' rule for bulk discounts only applies to other coupon codes " +
        "and ongoing sale pricing, not to loyalty points, which can still be redeemed on top of a " +
        "bulk-discounted order total.";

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
