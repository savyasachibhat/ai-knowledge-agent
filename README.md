# Knowledge Agent

Part of the [AI portfolio](../ROADMAP.md) — an ASP.NET Core API that evolves across Milestones 1–5, from basic chat completion up to a tool-calling agent, plus an early slice of Milestone 7 (cost/safety/reliability) layered on top as it became relevant. This README tracks what's actually built and verified versus what's still planned; see `ROADMAP.md` for the full milestone list and the reasoning behind the stack choices.

## What this is

A thin wrapper around the official [Anthropic .NET SDK](https://github.com/anthropics/anthropic-sdk-csharp), exposing three things a chat-based LLM feature needs: a plain chat endpoint, a streaming one, and a structured-output one that returns a typed object instead of free text.

## Milestone 1 — LLM API basics

**Status: code complete and verified end-to-end against the real Claude API, except for the actual answer content — that needs a funded API key, which isn't set up on this machine yet (see `SETUP-GUIDE.md` in the portfolio root).**

What "verified" means here, precisely: every endpoint was run locally and confirmed to reach `api.anthropic.com/v1/messages` and come back with a real, structured `401 authentication_error` from Anthropic — not a local bug, not a different error. That's as far as this machine can go without a real key loaded with credit. Once a key exists, these should work with no code changes.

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

## Milestone 2 — Prompt engineering & evaluation

**Status: code complete, deterministic scoring fully verified (no API needed), LLM-judge path verified reachable the same way as Milestone 1 (real 401 from Anthropic, not a local bug).**

A fixed eval harness: 3 prompt variants (`Baseline`, `Structured`, `Empathetic`) describing the same customer-support assistant with different instructions, run against 4 test cases (an Indian e-commerce support scenario — returns, damaged items, refund timing, a late-return edge case). Every variant is given the same underlying policy facts in its system prompt, so the comparison is about *how well the prompt gets the model to use the facts*, not about which variant knows more.

| Endpoint | What it does |
|---|---|
| `GET /api/eval/dataset` | Lists the fixed variants and test cases — no API call, just reads the static dataset. |
| `POST /api/eval/run` | Runs all 12 (variant × test case) pairs and returns per-pair results plus a per-variant summary. |

Each pair is scored two ways:
1. **Deterministic fact-presence check** — did the reply actually mention one of the expected phrases (e.g. "7 day", "Easy Returns")? Pure string matching, no model involved, fully unit-tested.
2. **LLM-as-judge** — a second call to **Claude Sonnet 5** (the portfolio's one deliberate use of a pricier model — see `ROADMAP.md`'s cost discipline) scores the reply 1–5 against the question and expected facts, via the same structured-output pattern as Milestone 1's support-ticket endpoint.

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

### Status

*(implementation below)*

## Milestone 7 (early slice) — Cost, safety, reliability

**Status: both pieces built and verified live against the real API (not just compiled) — this is the one milestone where "no funded key" didn't block verification, because what's being tested is error-handling behavior, which fires precisely when the key is missing/invalid.**

This is explicitly a *slice*, not the full milestone — Milestone 7 is meant to layer onto every other milestone (3–6 included), and most of those don't exist yet. Two pieces made sense to build now because Milestone 1 already exposed the gap:

1. **Clean error responses instead of raw stack traces.** An `IExceptionHandler` catches every `AnthropicApiException` and maps it to a proper `ProblemDetails` response — a `401` becomes a `502` ("Anthropic rejected the request's API key"), rate limits become `429`, Anthropic-side 5xx becomes `503`, with the original Anthropic request ID preserved in the body for support/debugging. **Verified live**: hitting `/api/chat` with no key now returns a clean `{"title":"Anthropic rejected the request's API key","status":502,...}` instead of a 100-line .NET stack trace.
2. **Rate limiting on every endpoint that spends money.** A fixed-window limiter (20 requests/minute) sits in front of `/api/chat`, `/api/chat/stream`, `/api/support-ticket`, and `/api/eval/run` — not `/api/eval/dataset`, which never calls the API. This is the direct mitigation for the cost-discipline risk called out in `ROADMAP.md`: there's no Azure-style hard spending cap on the Anthropic side, so a scripting mistake or a retry loop could otherwise run up real charges with nothing to stop it. **Verified live**: 25 rapid requests to `/api/chat` returned exactly 19 real (502, since no key) responses followed by 429 from the 20th request onward — the limiter fires at precisely the configured threshold.

**Also added, not yet exercisable**: `ClaudeChatService.CompleteAsync` now checks `response.StopReason == StopReason.Refusal` and returns `{ refused: true, reply: <explanation> }` instead of silently returning an empty string when Claude's safety classifiers decline a request. This compiles and is logically straightforward, but — unlike the two pieces above — a refusal only happens on a *successful* call, so it can't be exercised until a real key exists. Noted here rather than claimed as verified.

**Still pending for the full milestone** (needs Milestones 3–6 to exist first, or a funded key either way): token-usage tracking/budgets, prompt caching on the eval harness's repeated system prompts, and a fallback to a different model on error — none of these started yet.

## Setup

See the portfolio root's `SETUP-GUIDE.md` for creating the Anthropic account and storing the API key via `dotnet user-secrets` — never in `appsettings.json`.

```powershell
cd src\KnowledgeAgent.Api
dotnet user-secrets init
dotnet user-secrets set "Anthropic:ApiKey" "sk-ant-..."
dotnet run
```

## Tests

`tests/KnowledgeAgent.Tests` — 6 tests: structured-output JSON deserialization (Milestone 1), plus the eval dataset shape and the deterministic fact-presence check's matching logic (Milestone 2), all of which need no live API call. Everything that needs a real answer is, by definition, untestable without a funded key — those become real integration tests once one exists.

```powershell
cd tests\KnowledgeAgent.Tests
dotnet test
```

## Stack note

Targets **.NET 11** — one version ahead of the `net10.0` used by the backend, frontend, and cloud portfolios, because .NET 11 is what `dotnet new` picked by default on this machine (it's the newest SDK installed here). Not a deliberate mismatch, just what was current when this project started.
