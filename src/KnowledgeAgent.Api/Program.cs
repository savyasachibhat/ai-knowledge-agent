using System.Threading.RateLimiting;
using Anthropic;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Data;
using KnowledgeAgent.Api.Middleware;
using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();

builder.Services
    .AddOptions<AnthropicOptions>()
    .Bind(builder.Configuration.GetSection(AnthropicOptions.SectionName));

builder.Services.AddSingleton(sp =>
{
    var options = sp.GetRequiredService<IOptions<AnthropicOptions>>().Value;
    return new AnthropicClient { ApiKey = options.ApiKey };
});

builder.Services.AddSingleton<TokenUsageTracker>();
builder.Services.AddSingleton<ClaudeChatService>();
builder.Services.AddSingleton<PromptEvalService>();

builder.Services
    .AddOptions<VoyageOptions>()
    .Bind(builder.Configuration.GetSection(VoyageOptions.SectionName));
builder.Services.AddHttpClient(nameof(VoyageEmbeddingClient));
builder.Services.AddSingleton<VoyageEmbeddingClient>();
builder.Services.AddSingleton<DocumentSearchService>();
builder.Services.AddSingleton<RagAnswerService>();
builder.Services.AddSingleton<AgentService>();

// Milestone 7 (cost, safety, reliability) — a clean, typed response for Anthropic API
// failures instead of a raw 500, and a rate limiter on every endpoint that actually spends
// money, so a scripting mistake or a runaway loop can't silently burn through the prepaid
// credit (see ROADMAP.md's cost-discipline notes - there's no Azure-style hard spending cap
// on the Anthropic side).
builder.Services.AddExceptionHandler<AnthropicExceptionHandler>();
builder.Services.AddProblemDetails();

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("anthropic-calls", limiterOptions =>
    {
        limiterOptions.PermitLimit = 20;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit = 0;
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseRateLimiter();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Milestone 1 — LLM API basics: chat completion, streaming, system prompts, structured JSON output.

app.MapPost("/api/chat", async (ChatRequest request, ClaudeChatService chat, CancellationToken cancellationToken) =>
{
    var response = await chat.CompleteAsync(request, cancellationToken);
    return Results.Ok(response);
})
.WithName("Chat")
.WithSummary("Single-turn chat completion against Claude.")
.RequireRateLimiting("anthropic-calls");

app.MapPost("/api/chat/stream", async (ChatRequest request, ClaudeChatService chat, HttpResponse httpResponse, CancellationToken cancellationToken) =>
{
    httpResponse.ContentType = "text/event-stream";
    httpResponse.Headers.CacheControl = "no-cache";

    await foreach (var chunk in chat.StreamAsync(request, cancellationToken))
    {
        await httpResponse.WriteAsync($"data: {chunk}\n\n", cancellationToken);
        await httpResponse.Body.FlushAsync(cancellationToken);
    }

    await httpResponse.WriteAsync("event: done\ndata: {}\n\n", cancellationToken);
})
.WithName("ChatStream")
.WithSummary("Server-sent-events streaming chat completion.")
.RequireRateLimiting("anthropic-calls");

app.MapPost("/api/support-ticket", async (SupportTicketRequest request, ClaudeChatService chat, CancellationToken cancellationToken) =>
{
    var summary = await chat.ExtractSupportTicketAsync(request.RawText, cancellationToken);
    return summary is null ? Results.UnprocessableEntity() : Results.Ok(summary);
})
.WithName("ExtractSupportTicket")
.WithSummary("Structured-output example: free text -> a typed, schema-validated JSON object.")
.RequireRateLimiting("anthropic-calls");

// Milestone 2 — prompt engineering & evaluation: run every prompt variant against every test
// case, score with a deterministic fact-presence check plus an LLM-as-judge pass.

app.MapPost("/api/eval/run", async (PromptEvalService evalService, CancellationToken cancellationToken) =>
{
    var response = await evalService.RunAsync(cancellationToken);
    return Results.Ok(response);
})
.WithName("RunPromptEval")
.WithSummary("Run the fixed prompt-variant x test-case matrix and return deterministic + judge scores.")
.RequireRateLimiting("anthropic-calls");

app.MapGet("/api/eval/dataset", () => Results.Ok(new
{
    Variants = EvalDataset.Variants.Select(v => v.Name),
    TestCases = EvalDataset.TestCases.Select(t => new { t.Name, t.Question }),
}))
.WithName("GetEvalDataset")
.WithSummary("List the fixed prompt variants and test cases the eval harness runs, without calling the API.");

// Milestone 3 — embeddings & semantic search: no LLM call anywhere here, see the README's
// "LLM vs embedding model" note for why this is a separate concern from Milestones 1/2/5.

app.MapPost("/api/documents/search", async (DocumentSearchRequest request, DocumentSearchService search, CancellationToken cancellationToken) =>
{
    var results = await search.SearchAsync(request.Query, request.TopK ?? 3, cancellationToken);
    return Results.Ok(results);
})
.WithName("SearchDocuments")
.WithSummary("Semantic search over the seed knowledge base - embeds the query via Voyage AI, no Claude call involved.");

app.MapGet("/api/documents", () => Results.Ok(SeedDocuments.All.Select(d => d.Title)))
.WithName("ListDocuments")
.WithSummary("List the seed document titles - no embedding call, just reads the static dataset.");

// Milestone 4 — RAG app: upload a new document (chunked + embedded via Voyage AI), then ask
// a question and get an answer grounded in the retrieved chunks with Claude's structured
// citations pointing back to the source documents.

app.MapPost("/api/documents/add", async (AddDocumentRequest request, DocumentSearchService search, CancellationToken cancellationToken) =>
{
    var chunkCount = await search.AddDocumentAsync(request.Title, request.Text, cancellationToken);
    return Results.Ok(new AddDocumentResponse(chunkCount));
})
.WithName("AddDocument")
.WithSummary("Chunk, embed (Voyage AI), and index a new document into the same store Milestone 3 searches.");

app.MapPost("/api/rag/ask", async (RagAskRequest request, RagAnswerService rag, CancellationToken cancellationToken) =>
{
    var response = await rag.AskAsync(request.Question, request.TopK ?? 3, cancellationToken);
    return Results.Ok(response);
})
.WithName("RagAsk")
.WithSummary("Retrieval-augmented answer: retrieves top-K chunks, asks Claude with citations enabled.")
.RequireRateLimiting("anthropic-calls");

// Milestone 5 — tool/function calling & agents: Claude decides, on its own, whether it needs
// to call this app's search_documents/list_documents tools before answering, in a loop that
// runs until a final answer or a safety iteration cap.

app.MapPost("/api/agent/ask", async (AgentAskRequest request, AgentService agent, CancellationToken cancellationToken) =>
{
    var response = await agent.AskAsync(request.Question, cancellationToken);
    return Results.Ok(response);
})
.WithName("AgentAsk")
.WithSummary("Agent loop: Claude calls this app's own search/list tools as needed before giving a final answer.")
.RequireRateLimiting("anthropic-calls");

// Milestone 7 (full scope) — token-usage tracking/budgets, prompt caching (see
// PromptEvalService), and model fallback (see ClaudeChatService.CreateWithFallbackAsync),
// layered onto the milestones above now that they all exist.

app.MapGet("/api/usage", (TokenUsageTracker tracker) => Results.Ok(tracker.GetSnapshot()))
.WithName("GetUsage")
.WithSummary("Cumulative token usage and estimated spend across every Anthropic call this process has made - no API call itself.");

app.Run();
