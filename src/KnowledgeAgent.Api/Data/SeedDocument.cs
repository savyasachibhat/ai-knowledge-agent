using Microsoft.Extensions.VectorData;

namespace KnowledgeAgent.Api.Data;

/// <summary>
/// One row in the in-memory vector store. Dimensions must match VoyageOptions.OutputDimension.
/// </summary>
public sealed class SeedDocument
{
    [VectorStoreKey]
    public string Id { get; set; } = string.Empty;

    [VectorStoreData]
    public string Title { get; set; } = string.Empty;

    [VectorStoreData]
    public string Text { get; set; } = string.Empty;

    [VectorStoreVector(512)]
    public ReadOnlyMemory<float> Embedding { get; set; }
}

/// <summary>
/// A small knowledge base for the same fictional Indian e-commerce company used in
/// Milestone 2's eval harness - reusing the domain instead of inventing a new one, and
/// setting up the same seed set Milestone 4's RAG app will retrieve from.
/// </summary>
public static class SeedDocuments
{
    public static readonly IReadOnlyList<(string Title, string Text)> All =
    [
        ("Return policy",
            "Returns are accepted within 7 days of delivery under the 'Easy Returns' policy. " +
            "The item must be unused, in its original packaging, with all tags attached."),
        ("Refund timing",
            "Refunds are processed within 5-7 business days of the returned item being received " +
            "at our warehouse. Refunds go back to the original payment method."),
        ("Damaged item policy",
            "If an item arrives damaged, replacement requests are handled within 48 hours under " +
            "the 'Damage Protection' policy. Photos of the damage are required at the time of request."),
        ("Shipping zones",
            "We currently ship to all states and union territories across India except for select " +
            "remote pin codes in Jammu & Kashmir and the northeastern states, where delivery partners " +
            "do not yet operate."),
        ("Payment methods",
            "We accept UPI, major debit and credit cards, net banking, and Cash on Delivery (COD) for " +
            "orders under ₹5,000. COD carries a flat ₹49 handling fee."),
        ("Warranty on electronics",
            "Electronics items carry the original manufacturer's warranty, typically 1 year for " +
            "appliances and 2 years for premium electronics. Warranty claims are routed directly to " +
            "the manufacturer's service centre, not handled by us."),
        ("Loyalty programme",
            "The Priya Rewards programme gives 1 point per ₹100 spent. 100 points can be redeemed for " +
            "₹50 off a future order. Points expire 12 months after they are earned."),
        ("Bulk order discounts",
            "Orders of 10 or more units of the same product qualify for a 5% bulk discount, and 20 or " +
            "more units qualify for 8%. Bulk discounts cannot be combined with other coupon codes."),
        ("Customer support hours",
            "Customer support is available Monday to Saturday, 9 AM to 8 PM IST, by chat and phone. " +
            "Email support is monitored 7 days a week with a 24-hour response target."),
        ("Cancellation policy",
            "Orders can be cancelled free of charge any time before they are shipped. Once an order " +
            "has shipped, it can no longer be cancelled - it must be returned after delivery instead."),
    ];
}
