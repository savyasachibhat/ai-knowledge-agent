# Knowledge Agent

Part of the [AI portfolio](../ROADMAP.md) — an ASP.NET Core API that evolves across Milestones 1–5, from basic chat completion up to a tool-calling agent. This README tracks what's actually built and verified versus what's still planned; see `ROADMAP.md` for the full milestone list and the reasoning behind the stack choices.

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

### Known, deliberate gap

Unhandled exceptions from the Anthropic SDK (like the 401 above) currently bubble up as a raw ASP.NET Core developer-exception-page 500. That's fine for now — turning that into a clean, typed error response (so a real 401, rate limit, or overload reads as something sensible to a caller) is explicitly Milestone 7's job (cost/safety/reliability), not this one's. Don't "fix" it here; it'll get addressed properly when that milestone starts.

## Setup

See the portfolio root's `SETUP-GUIDE.md` for creating the Anthropic account and storing the API key via `dotnet user-secrets` — never in `appsettings.json`.

```powershell
cd src\KnowledgeAgent.Api
dotnet user-secrets init
dotnet user-secrets set "Anthropic:ApiKey" "sk-ant-..."
dotnet run
```

## Tests

`tests/KnowledgeAgent.Tests` — currently one test, confirming the structured-output JSON (camelCase, as Claude returns it) deserializes correctly onto the PascalCase C# record. Everything that needs a live API call is, by definition, untestable without a funded key — those become real integration tests once one exists.

```powershell
cd tests\KnowledgeAgent.Tests
dotnet test
```

## Stack note

Targets **.NET 11** — one version ahead of the `net10.0` used by the backend, frontend, and cloud portfolios, because .NET 11 is what `dotnet new` picked by default on this machine (it's the newest SDK installed here). Not a deliberate mismatch, just what was current when this project started.
