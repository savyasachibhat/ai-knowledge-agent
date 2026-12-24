# Knowledge Agent

Part of the [AI portfolio](../ROADMAP.md) — an ASP.NET Core API that evolves across Milestones 1–5, from basic chat completion up to a tool-calling agent, plus an early slice of Milestone 7 (cost/safety/reliability) layered on top as it became relevant. This README tracks what's actually built and verified versus what's still planned; see `ROADMAP.md` for the full milestone list and the reasoning behind the stack choices.

## What this is

A thin wrapper around the official [Anthropic .NET SDK](https://github.com/anthropics/anthropic-sdk-csharp), exposing three things a chat-based LLM feature needs: a plain chat endpoint, a streaming one, and a structured-output one that returns a typed object instead of free text.

## Milestone 1 — LLM API basics

**Status: done and fully verified live — real Claude answers, not just "reaches the API."** A funded key now exists; every endpoint below was actually exercised against it.

The first genuinely successful Claude response in this entire portfolio: *"Hello, I'm Claude, an AI assistant made by Anthropic."* Also confirmed: a pirate-persona system-prompt test (in-character, correct, elaborate), real token-by-token SSE streaming, and the support-ticket structured-output endpoint correctly extracting a typed object from free text.

| Endpoint | What it does |
|---|---|
| `POST /api/chat` | Single-turn chat completion. Takes `{ message, systemPrompt? }`, returns the reply plus token usage. |
| `POST /api/chat/stream` | Same thing, but as a server-sent-events stream — the reply arrives token-by-token instead of all at once. |
| `POST /api/support-ticket` | Structured output: give it a free-text support message, get back a typed `{ customerName, issueCategory, priority, summary }` object, validated against a JSON schema rather than hoped-for. |

Default model is **Claude Haiku 4.5** (cheapest tier — see the portfolio's cost-discipline notes), configurable via `Anthropic:Model` in `appsettings.json` without a code change.

### A real gap in the official SDK's documented shape vs. what's actually shipped

The Anthropic .NET SDK's own reference examples show messages built like `new() { Role = Role.User, Content = "..." }` — a flat object with settable `Role`/`Content` properties. **The installed package (`Anthropic` v13.24.0) does not work that way.** `MessageParam` is a read-only union type; you build a message with `new UserMessageParam { Content = "..." }` (or `AssistantMessageParam`/`SystemMessageParam`), and it converts implicitly into `MessageParam` when it goes into the `Messages` list. This was found by writing a small throwaway reflection probe against the installed DLL rather than guessing through repeated failed builds — worth knowing if you hit the same mismatch upgrading the package later: check what's actually in the installed version before assuming the docs are current.

### Gap closed

Unhandled exceptions from the Anthropic SDK used to bubble up as a raw ASP.NET Core developer-exception-page 500. **Fixed as part of Milestone 7**, below — see that section for the clean error response this turned into.

### A real bug only a funded key could expose: sending `system: null` is not the same as omitting it

Before a real key existed, requests with no `systemPrompt` were built as `System = request.SystemPrompt!` — passing `null` through, on the assumption that an absent system prompt was a harmless, intended value. That assumption was never actually tested against the live API, and it was wrong: the real Anthropic API rejects an explicit `"system": null` in the request body with `400 system: Input should be a valid array` — it wants the field either populated or **not present at all**, not present-and-null. Since `System` is an init-only property, the fix is two separate object initializers (one with `System` set, one without) rather than a post-construction conditional assignment. This only surfaced once authentication succeeded — every earlier test against this machine's missing key failed on the `401` before the request body was ever validated, so the bug was invisible until today.

## Milestone 2 — Prompt engineering & evaluation

**Status: done and fully verified live — real judged scores, not just a working harness.**

A fixed eval harness: 3 prompt variants (`Baseline`, `Structured`, `Empathetic`) describing the same customer-support assistant with different instructions, run against 4 test cases (an Indian e-commerce support scenario — returns, damaged items, refund timing, a late-return edge case). Every variant is given the same underlying policy facts in its system prompt, so the comparison is about *how well the prompt gets the model to use the facts*, not about which variant knows more.

| Endpoint | What it does |
|---|---|
| `GET /api/eval/dataset` | Lists the fixed variants and test cases — no API call, just reads the static dataset. |
| `POST /api/eval/run` | Runs all 12 (variant × test case) pairs and returns per-pair results plus a per-variant summary. |

Each pair is scored two ways:
1. **Deterministic fact-presence check** — did the reply actually mention one of the expected phrases (e.g. "7 day", "Easy Returns")? Pure string matching, no model involved, fully unit-tested.
2. **LLM-as-judge** — a second call to **Claude Sonnet 5** (the portfolio's one deliberate use of a pricier model — see `ROADMAP.md`'s cost discipline) scores the reply 1–5 against the question and expected facts, via the same structured-output pattern as Milestone 1's support-ticket endpoint.

**Real result**: all 12 pairs passed the deterministic check and scored 5/5 from the judge, with specific rationales ("includes both expected facts... clear and well-written"). All three variants performed equally well here — a legitimate, honest finding, not a disappointing one: Haiku 4.5 is capable enough at this simple, well-specified task that the prompt-engineering differences between variants didn't move the needle. A harder or more ambiguous task would be more likely to actually separate the variants; this dataset doesn't claim to be that.

### A second real bug, also only visible with a funded key: unsupported JSON Schema constraints

The judge's structured-output schema included `"minimum": 1, "maximum": 5` on the `score` property. Claude's structured-output feature **does not support numeric constraints** (`minimum`/`maximum`/`multipleOf`) — the Python and TypeScript SDKs silently strip unsupported constraints client-side before sending the request, but the C# SDK does not, so the real API rejected every judge call outright: `400 output_config.format.schema: For 'integer' type, properties maximum, minimum are not supported`. Because the judge call's failure path (`catch (AnthropicApiException)`) returned `null` with **no logging at all**, this was invisible — the eval harness looked like it was working (all 12 pairs completed, deterministic checks all passed), it just silently had no judge scores. Fixed two ways: removed the unsupported constraints from the schema (the 1-5 range is now enforced only by the prompt instructions), and added actual logging to that catch block so a future failure like this doesn't go unnoticed again.

A failed call (missing key, rate limit, overload) is caught per-pair and recorded as a failed result rather than crashing the whole run — confirmed by actually running all 12 pairs against the real API with no key loaded: every pair reached Anthropic, got a real `401`, and the harness still returned a complete, correctly-aggregated response instead of blowing up on the first failure.

## Milestone 3 — Embeddings & semantic search

### Concept first: an LLM model and an embedding model do two completely different jobs

Everything in Milestones 1 and 2 used a **chat/completion model** (Claude Haiku 4.5, Claude Sonnet 5) — you give it text, it *generates new text* back: an answer, a summary, a JSON object. It reasons, follows instructions, and writes.

An **embedding model** doesn't generate anything. You give it text, and it gives you back a fixed-length list of numbers (a "vector," e.g. 1,024 numbers) that represents *what the text means*. It never writes a sentence. Its only job: text in, a point in meaning-space out. Two pieces of text about similar things produce vectors that sit close together; unrelated text produces vectors far apart. That's the entire capability — nothing more.

**Why you need both, not just one:**

- An embedding model is **cheap and fast at comparing meaning across a lot of text**, but it can't write you an answer.
- A chat model can **write a good answer**, but feeding it your entire document library on every single question would be slow, expensive, and often wouldn't even fit in its context window.

So the two get paired: the embedding model's job is to quickly narrow thousands of documents down to the handful that are actually relevant to the question (this is "semantic search" — Milestone 3, below). The chat model's job is to then read *just those few relevant documents* and write the actual answer (this becomes Milestone 4's RAG app — "Retrieval-Augmented Generation": retrieve the relevant pieces first, then generate an answer grounded in them).

A rough analogy: the embedding model is a librarian who can instantly point at the three books on the shelf most relevant to your question. The chat model is the person who actually reads those three books and explains the answer in plain language. Neither replaces the other.

**Why Claude + Voyage AI specifically, not Claude alone**: Claude (like most chat-focused LLMs) has no embedding endpoint of its own — Anthropic's models are built and trained for generation and reasoning, not for producing comparison-ready vectors. Voyage AI is Anthropic's own recommended embeddings partner for exactly this reason (see `ROADMAP.md`'s Strategy section) — this pairing is a standard, intentional architecture choice for a Claude-based RAG stack, not a workaround.

### Status: done and verified live — real semantic search, not keyword matching

| Endpoint | What it does |
|---|---|
| `GET /api/documents` | Lists the 10 seed document titles — no embedding call, just reads the static dataset. |
| `POST /api/documents/search` | Embeds the query via Voyage AI and returns the closest matching documents by meaning, not by shared words. |

**Vector store: Semantic Kernel's `Microsoft.SemanticKernel.Connectors.InMemory`**, per `ROADMAP.md`'s verify-or-fall-back rule for Semantic Kernel. Unlike the earlier uncertainty around SK's *Anthropic chat connector* (still unverified, still deferred to Milestone 5), the **Vector Store abstraction is provider-agnostic** — it just stores and searches float arrays, with no opinion about which embedding service produced them — so it was tried directly rather than assumed risky. It's a `-preview` package (not GA yet), but the API surface (`GetCollection<TKey,TRecord>`, attribute-decorated record types, `UpsertAsync`/`SearchAsync`) worked exactly as the reflection probe showed, first try, no compiler surprises.

**Embeddings: Voyage AI, raw HTTP** (no official .NET SDK, same reasoning as Gemini in `04-llm-provider-playground`). 10 seed documents (the same fictional e-commerce company's policies used in Milestone 2 — returns, refunds, damage, shipping, payments, warranty, loyalty, bulk discounts, support hours, cancellation) get embedded once, lazily, on first search.

**Verified live, with real queries that have no word overlap with the matched document** — this is the actual proof semantic search is doing something keyword search couldn't:
- *"my product arrived broken, what can I do?"* → top result: **Damaged item policy** (shares zero words with "broken" — the document says "damaged")
- *"how do I earn points on my purchases?"* → top result: **Loyalty programme**
- *"can i pay cash when the delivery person arrives?"* → top result: **Payment methods** (confirmed after the rate-limit fix below, on a fresh run)

One of these also became an automated test (`DocumentSearchServiceTests`), asserting the correct document comes back for a paraphrased query, not just that the call doesn't throw.

### A real bug found by testing, not a code bug — Voyage's free-tier rate limit

Running several searches in quick succession returned a real `429` from Voyage: **a Voyage account with no payment method on file is rate-limited to 3 requests/minute** (the 200M free *tokens* still apply regardless — this is a separate, stricter limit that only loosens once a card is on file, found by hitting it, not from the docs). Since seeding + one search already costs 2 of those 3 requests, a couple of quick manual test queries exhausted it.

Fixed with a single retry: `VoyageEmbeddingClient` now waits 21 seconds and retries once on a 429 before giving up. Not a full backoff/circuit-breaker system — that's genuinely Milestone 7's territory once it covers Milestones 3+ — but enough that the feature works smoothly within Voyage's actual free-tier behavior instead of falling over the moment you test it more than twice in a minute.

## Milestone 4 — RAG app (Retrieval-Augmented Generation)

**Status: done and fully verified live — real retrieval, a real Claude answer, and real structured citations pointing back to the source document.**

This is the pairing described in Milestone 3's "LLM vs. embedding model" note made concrete: retrieve the relevant chunks with the embedding model, then hand them to the chat model to actually answer the question.

| Endpoint | What it does |
|---|---|
| `POST /api/documents/add` | Takes `{ title, text }`, splits it into chunks (`DocumentChunker`), embeds each chunk via Voyage AI, and indexes it into the same vector store Milestone 3's search reads from. Returns the chunk count. |
| `POST /api/rag/ask` | Takes `{ question, topK? }`, retrieves the top-K matching chunks, and sends them to Claude as real document content blocks with citations enabled — not a prompt asking the model to self-report sources. Returns `{ answer, citations, sourceDocuments }`. |

**Chunking**: `DocumentChunker` splits on blank-line paragraph breaks, falling back to fixed-size windows only for a single paragraph longer than the chunk limit (500 chars). Pure and deterministic — no API call, fully unit-tested (`DocumentChunkerTests`).

**Citations are a real Claude feature, not a convention asked for in the prompt**: each retrieved chunk is sent as a `DocumentBlockParam` with `Citations = new CitationsConfigParam { Enabled = true }`. Claude's response comes back with `TextCitation` entries (`CitationCharLocation` for plain-text documents) carrying the exact cited text and which document it came from — parsed straight into `RagCitation` without any text-parsing or regex on the model's output.

**Verified live, end to end**, including a document that didn't exist until this test added it:
- Asked *"what happens if my order arrives damaged?"* against the 10 seed documents → correct answer, two citations, both correctly attributed to **Damaged item policy**.
- Uploaded a new document (*"Festive season extended returns"*, a fictional Diwali-sale return-window policy, via `POST /api/documents/add`) → 2 chunks indexed.
- Asked *"how long is the return window during Diwali sales?"* → correct answer ("15 days for non-perishable items"), with the citation correctly pointing to the newly-uploaded **Festive season extended returns** document, not one of the original 10 — confirming new documents are retrievable and citable immediately, not just the seed set.

No new bugs this milestone — the earlier Milestone 1 (`system: null`) and Milestone 2 (unsupported schema constraints) fixes meant this was the first milestone built after a funded key existed where the first live run just worked.

## Milestone 5 — Tool/function calling & agents

**Status: done and fully verified live — Claude genuinely decides, on its own, whether it needs a tool before answering, not a scripted branch.**

**No Semantic Kernel plugin layer here.** `ROADMAP.md`'s strategy flagged Semantic Kernel's Anthropic chat connector as unverified, to be tried at this milestone with a documented fallback if it turned out thin. A NuGet search (`dotnet package search anthropic`) turned up no official `Microsoft.SemanticKernel.Connectors.Anthropic` package at all — only unrelated packages under different Microsoft AI frameworks (`Microsoft.Agents.AI.Anthropic`, `Microsoft.KernelMemory.AI.Anthropic`), not Semantic Kernel's own connector namespace. Per the stated verify-or-fall-back rule, this goes straight to Claude's native `tool_use` feature via the same official Anthropic SDK already proven across Milestones 1–4, rather than reach for a thin/unofficial community package.

| Endpoint | What it does |
|---|---|
| `POST /api/agent/ask` | Takes `{ question }`. Runs an agent loop: Claude is given two tools (`search_documents`, `list_documents`) and decides for itself whether to call one before answering. Returns `{ answer, toolCalls, iterations, hitIterationLimit }`. |

**The two tools**:
- `search_documents(query, topK?)` — wraps Milestone 3's `DocumentSearchService.SearchAsync`. The tool description explicitly tells Claude to use this before answering any policy question rather than guess at specifics.
- `list_documents()` — lists the 10 seed document titles, no embedding call involved, for "what topics do you have?"-style meta-questions.

**The loop** (`AgentService.AskAsync`): send the conversation so far plus the tool definitions; if `response.StopReason == StopReason.ToolUse`, run the requested tool(s) locally, append the assistant's turn and a new user turn carrying the tool result(s) back into the conversation, and go again — up to a 5-iteration safety cap (returns an explicit `hitIterationLimit: true` rather than silently looping forever or truncating, same "don't swallow a failure mode silently" lesson from Milestone 2's bug).

**Verified live with two different questions, each correctly routed to a different tool**:
- *"what happens if my order arrives damaged, and how many days do I have?"* → Claude called `search_documents`, got back the Damaged item policy and two unrelated documents, and answered correctly (48-hour replacement window, photos required) using only the right one — in 2 iterations.
- *"what topics or policy documents do you have access to?"* → Claude called `list_documents` instead (not `search_documents` — it correctly recognized this wasn't a question answerable by any single document's contents) and listed all 10 titles accurately.

**One real test-infrastructure bug found and fixed while verifying**: the full test suite failed intermittently with Voyage's known 3-RPM-without-a-card 429 even though every live test passed individually — because xunit runs test classes in parallel by default, and `DocumentSearchServiceTests`, `RagAnswerServiceTests`, and `AgentServiceTests` each built their own `DocumentSearchService` and independently re-seeded all 10 documents, for 6 Voyage calls fired close together instead of the expected handful. Fixed two ways: an xunit collection (`[Collection("Live API tests")]`, `DisableParallelization = true`) so these three classes run sequentially, and a shared `LiveApiFixture` (`ICollectionFixture<LiveApiFixture>`) so the seed only happens once across all three test classes instead of three times — down to 4 Voyage calls total. Confirmed by actually running the full suite repeatedly, not assumed from the fix alone.

## Milestone 7 (early slice) — Cost, safety, reliability

**Status: both pieces built and verified live against the real API (not just compiled) — this is the one milestone where "no funded key" didn't block verification, because what's being tested is error-handling behavior, which fires precisely when the key is missing/invalid.**

This is explicitly a *slice*, not the full milestone — Milestone 7 is meant to layer onto every other milestone (3–6 included), and most of those don't exist yet. Two pieces made sense to build now because Milestone 1 already exposed the gap:

1. **Clean error responses instead of raw stack traces.** An `IExceptionHandler` catches every `AnthropicApiException` and maps it to a proper `ProblemDetails` response — a `401` becomes a `502` ("Anthropic rejected the request's API key"), rate limits become `429`, Anthropic-side 5xx becomes `503`, with the original Anthropic request ID preserved in the body for support/debugging. **Verified live**: hitting `/api/chat` with no key now returns a clean `{"title":"Anthropic rejected the request's API key","status":502,...}` instead of a 100-line .NET stack trace.
2. **Rate limiting on every endpoint that spends money.** A fixed-window limiter (20 requests/minute) sits in front of `/api/chat`, `/api/chat/stream`, `/api/support-ticket`, `/api/eval/run`, `/api/rag/ask`, and (added with Milestone 5) `/api/agent/ask` — not `/api/eval/dataset` or `/api/documents/add`, which only call Voyage, a separate budget with its own rate limit (see Milestone 3). This is the direct mitigation for the cost-discipline risk called out in `ROADMAP.md`: there's no Azure-style hard spending cap on the Anthropic side, so a scripting mistake or a retry loop could otherwise run up real charges with nothing to stop it. **Verified live**: 25 rapid requests to `/api/chat` returned exactly 19 real (502, since no key) responses followed by 429 from the 20th request onward — the limiter fires at precisely the configured threshold.

**Also added, not yet exercisable**: `ClaudeChatService.CompleteAsync` now checks `response.StopReason == StopReason.Refusal` and returns `{ refused: true, reply: <explanation> }` instead of silently returning an empty string when Claude's safety classifiers decline a request. This compiles and is logically straightforward, but — unlike the two pieces above — a refusal only happens on a *successful* call, so it can't be exercised until a real key exists. Noted here rather than claimed as verified.

**Still pending for the full milestone** (needs Milestones 3–6 to exist first, or a funded key either way): token-usage tracking/budgets, prompt caching on the eval harness's repeated system prompts, and a fallback to a different model on error — none of these started yet.

## Setup

See the portfolio root's `SETUP-GUIDE.md` for creating the Anthropic account and storing the API key via `dotnet user-secrets` — never in `appsettings.json`.

```powershell
cd src\KnowledgeAgent.Api
dotnet user-secrets init
dotnet user-secrets set "Anthropic:ApiKey" "sk-ant-..."
dotnet user-secrets set "VoyageAi:ApiKey" "pa-..."
dotnet run
```

## Tests

`tests/KnowledgeAgent.Tests` — 14 tests. Milestones 1–2's tests need no live API call (structured-output deserialization, eval dataset shape, deterministic fact-presence matching). Milestone 3 adds the seed-document shape checks (also no API call) plus one genuine live integration test against the real Voyage API (`DocumentSearchServiceTests`). Milestone 4 adds `DocumentChunkerTests` (pure, no API call) plus `RagAnswerServiceTests`, a live integration test against both the real Voyage and Anthropic APIs that asserts the retrieved answer actually cites the correct document. Milestone 5 adds `AgentServiceTests`, a live test asserting Claude actually calls `search_documents` and answers correctly. All three live-API test classes (`DocumentSearchServiceTests`, `RagAnswerServiceTests`, `AgentServiceTests`) share one `LiveApiFixture` (an xunit collection fixture) so the seed documents are embedded once per test run, not once per class, and run sequentially rather than xunit's default per-class parallelism — both needed to stay under Voyage's 3-RPM-without-a-card limit across the whole suite, not just one test at a time. All three self-skip rather than fail if their required key(s) aren't configured.

```powershell
cd tests\KnowledgeAgent.Tests
dotnet test
```

## Stack note

Targets **.NET 11** — one version ahead of the `net10.0` used by the backend, frontend, and cloud portfolios, because .NET 11 is what `dotnet new` picked by default on this machine (it's the newest SDK installed here). Not a deliberate mismatch, just what was current when this project started.
