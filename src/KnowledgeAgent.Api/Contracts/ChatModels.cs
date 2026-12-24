namespace KnowledgeAgent.Api.Contracts;

public sealed record ChatRequest(string Message, string? SystemPrompt = null);

public sealed record ChatResponse(string Reply, long InputTokens, long OutputTokens, string Model, bool Refused = false);

public sealed record SupportTicketRequest(string RawText);

public sealed record SupportTicketSummary(
    string CustomerName,
    string IssueCategory,
    string Priority,
    string Summary);

public sealed record DocumentSearchRequest(string Query, int? TopK = null);

public sealed record AddDocumentRequest(string Title, string Text);

public sealed record AddDocumentResponse(int ChunkCount);

public sealed record RagAskRequest(string Question, int? TopK = null);

public sealed record RagCitation(string? DocumentTitle, string CitedText);

public sealed record RagAnswerResponse(string Answer, IReadOnlyList<RagCitation> Citations, IReadOnlyList<string> SourceDocuments);

public sealed record AgentAskRequest(string Question);

public sealed record AgentToolCall(string ToolName, string Input, string ResultSummary);

public sealed record AgentAnswerResponse(string Answer, IReadOnlyList<AgentToolCall> ToolCalls, int Iterations, bool HitIterationLimit);
