using KnowledgeAgent.Api.Data;
using Microsoft.Extensions.VectorData;
using Microsoft.SemanticKernel.Connectors.InMemory;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Milestone 3 - embeddings &amp; semantic search. Embeds the seed documents once (lazily,
/// on first use) via Voyage AI, stores them in Semantic Kernel's in-memory vector store, and
/// answers searches by embedding the query and finding the closest stored vectors. No LLM
/// call anywhere in this class - see the README's "LLM vs embedding model" note for why.
/// </summary>
public sealed class DocumentSearchService
{
    private readonly VoyageEmbeddingClient _embeddingClient;
    private readonly VectorStoreCollection<string, SeedDocument> _collection;
    private readonly SemaphoreSlim _seedLock = new(1, 1);
    private bool _seeded;

    public DocumentSearchService(VoyageEmbeddingClient embeddingClient)
    {
        _embeddingClient = embeddingClient;
        var vectorStore = new InMemoryVectorStore();
        _collection = vectorStore.GetCollection<string, SeedDocument>("documents");
    }

    /// <summary>
    /// Milestone 4 - chunks the document, embeds each chunk, and adds them to the same
    /// collection Milestone 3's search already reads from. Returns how many chunks it split into.
    /// </summary>
    public async Task<int> AddDocumentAsync(string title, string fullText, CancellationToken cancellationToken)
    {
        await EnsureSeededAsync(cancellationToken);

        var chunks = DocumentChunker.Chunk(fullText);
        var embeddings = await _embeddingClient.EmbedAsync(chunks, "document", cancellationToken);

        var records = chunks.Zip(embeddings, (chunk, embedding) => new SeedDocument
        {
            Id = $"{title}#{Guid.NewGuid():N}",
            Title = title,
            Text = chunk,
            Embedding = new ReadOnlyMemory<float>(embedding),
        });

        await _collection.UpsertAsync(records, cancellationToken);

        return chunks.Count;
    }

    public async Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK, CancellationToken cancellationToken)
    {
        await EnsureSeededAsync(cancellationToken);

        var queryEmbeddings = await _embeddingClient.EmbedAsync([query], "query", cancellationToken);
        var queryVector = new ReadOnlyMemory<float>(queryEmbeddings[0]);

        var results = new List<SearchResult>();
        await foreach (var result in _collection.SearchAsync(queryVector, topK, cancellationToken: cancellationToken))
        {
            results.Add(new SearchResult(result.Record.Title, result.Record.Text, result.Score));
        }

        return results;
    }

    private async Task EnsureSeededAsync(CancellationToken cancellationToken)
    {
        if (_seeded)
        {
            return;
        }

        await _seedLock.WaitAsync(cancellationToken);
        try
        {
            if (_seeded)
            {
                return;
            }

            await _collection.EnsureCollectionExistsAsync(cancellationToken);

            var texts = SeedDocuments.All.Select(d => d.Text).ToList();
            var embeddings = await _embeddingClient.EmbedAsync(texts, "document", cancellationToken);

            var records = SeedDocuments.All.Zip(embeddings, (doc, embedding) => new SeedDocument
            {
                Id = doc.Title,
                Title = doc.Title,
                Text = doc.Text,
                Embedding = new ReadOnlyMemory<float>(embedding),
            });

            await _collection.UpsertAsync(records, cancellationToken);

            _seeded = true;
        }
        finally
        {
            _seedLock.Release();
        }
    }
}

public sealed record SearchResult(string Title, string Text, double? Score);
