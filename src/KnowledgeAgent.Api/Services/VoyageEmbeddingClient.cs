using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using KnowledgeAgent.Api.Options;
using Microsoft.Extensions.Options;

namespace KnowledgeAgent.Api.Services;

/// <summary>
/// Voyage AI has no official .NET SDK, so this is raw HTTP - same reasoning already applied
/// to Gemini in the provider-playground project. Request/response shape confirmed against
/// Voyage's own API reference before writing this, not guessed.
/// </summary>
public sealed class VoyageEmbeddingClient
{
    private readonly HttpClient _httpClient;
    private readonly VoyageOptions _options;

    public VoyageEmbeddingClient(IHttpClientFactory httpClientFactory, IOptions<VoyageOptions> options)
    {
        _httpClient = httpClientFactory.CreateClient(nameof(VoyageEmbeddingClient));
        _options = options.Value;
    }

    /// <summary>
    /// inputType should be "document" when embedding content to index, or "query" when
    /// embedding a search question - Voyage's own recommendation for better retrieval
    /// quality in this kind of asymmetric (short query vs. long document) search.
    /// </summary>
    // A Voyage account with no payment method on file (the normal state for this portfolio -
    // the 200M free tokens still apply either way) is rate-limited to 3 requests per minute,
    // found by actually hitting it during testing, not from the docs. One request every ~20s
    // stays under that, so a 429 gets one retry after a 21s wait rather than failing outright.
    private const int MaxAttempts = 2;
    private static readonly TimeSpan RateLimitBackoff = TimeSpan.FromSeconds(21);

    public async Task<IReadOnlyList<float[]>> EmbedAsync(
        IReadOnlyList<string> texts,
        string inputType,
        CancellationToken cancellationToken)
    {
        var requestBody = new JsonObject
        {
            ["input"] = new JsonArray(texts.Select(t => JsonValue.Create(t)).ToArray()),
            ["model"] = _options.Model,
            ["input_type"] = inputType,
            ["output_dimension"] = _options.OutputDimension,
        };
        var requestJson = requestBody.ToJsonString();

        HttpResponseMessage response;
        string body;
        var attempt = 0;
        while (true)
        {
            attempt++;
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{_options.BaseUrl}/embeddings")
            {
                Content = new StringContent(requestJson, Encoding.UTF8, "application/json"),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", _options.ApiKey);

            response = await _httpClient.SendAsync(request, cancellationToken);
            body = await response.Content.ReadAsStringAsync(cancellationToken);

            var isRateLimited = response.StatusCode == System.Net.HttpStatusCode.TooManyRequests;
            if (isRateLimited && attempt < MaxAttempts)
            {
                await Task.Delay(RateLimitBackoff, cancellationToken);
                continue;
            }

            break;
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"Voyage AI embeddings call failed ({(int)response.StatusCode}): {body}");
        }

        using var doc = JsonDocument.Parse(body);
        var data = doc.RootElement.GetProperty("data");

        // Voyage's own response isn't guaranteed to preserve input order per its docs, but
        // it does include an explicit "index" per item - sort by it rather than trust array
        // position, so a seed-document batch doesn't silently get embeddings mismatched to
        // the wrong document.
        var ordered = data.EnumerateArray()
            .Select(item => (
                Index: item.GetProperty("index").GetInt32(),
                Embedding: item.GetProperty("embedding").EnumerateArray().Select(v => v.GetSingle()).ToArray()))
            .OrderBy(x => x.Index)
            .Select(x => x.Embedding)
            .ToList();

        return ordered;
    }
}
