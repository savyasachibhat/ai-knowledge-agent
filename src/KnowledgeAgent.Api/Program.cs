using Anthropic;
using KnowledgeAgent.Api.Contracts;
using KnowledgeAgent.Api.Options;
using KnowledgeAgent.Api.Services;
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

builder.Services.AddSingleton<ClaudeChatService>();
builder.Services.AddSingleton<PromptEvalService>();

var app = builder.Build();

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
.WithSummary("Single-turn chat completion against Claude.");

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
.WithSummary("Server-sent-events streaming chat completion.");

app.MapPost("/api/support-ticket", async (SupportTicketRequest request, ClaudeChatService chat, CancellationToken cancellationToken) =>
{
    var summary = await chat.ExtractSupportTicketAsync(request.RawText, cancellationToken);
    return summary is null ? Results.UnprocessableEntity() : Results.Ok(summary);
})
.WithName("ExtractSupportTicket")
.WithSummary("Structured-output example: free text -> a typed, schema-validated JSON object.");

// Milestone 2 — prompt engineering & evaluation: run every prompt variant against every test
// case, score with a deterministic fact-presence check plus an LLM-as-judge pass.

app.MapPost("/api/eval/run", async (PromptEvalService evalService, CancellationToken cancellationToken) =>
{
    var response = await evalService.RunAsync(cancellationToken);
    return Results.Ok(response);
})
.WithName("RunPromptEval")
.WithSummary("Run the fixed prompt-variant x test-case matrix and return deterministic + judge scores.");

app.MapGet("/api/eval/dataset", () => Results.Ok(new
{
    Variants = EvalDataset.Variants.Select(v => v.Name),
    TestCases = EvalDataset.TestCases.Select(t => new { t.Name, t.Question }),
}))
.WithName("GetEvalDataset")
.WithSummary("List the fixed prompt variants and test cases the eval harness runs, without calling the API.");

app.Run();
