# Decide vocabulary biasing for names and technical terms

Type: grilling
Status: resolved

## Question

Whisper-class engines can bias recognition toward known vocabulary via an initial prompt (whisper.cpp exposes it; verify exactly how ticket 04's chosen stack — Whisper.net — surfaces it). Does the spec include biasing for the user's names and technical terms, and if so: a static prompt baked into config, an editable word list, or per-session hints? How large can the prompt be before it costs accuracy or latency, and who maintains the vocabulary? Resolve in a grilling session; the engine-capability fact is looked up, not asked.

Fact pack from [Define the transcription-backend interface contract](08-backend-interface.md) ([backend-api-facts.md](../research/backend-api-facts.md)): Whisper.net exposes whisper.cpp's `--prompt` as `WithPrompt(string)` (marked EXPERIMENTAL) plus `WithCarryInitialPrompt`; GBNF `WithGrammar()` also exists for vocabulary constraints. Cloud asymmetry: OpenAI accepts a `prompt` param; Azure batch has none (custom speech models only) — biasing is a local-only, best-effort capability. The contract already carries an optional `vocabularyBias` parameter (unpopulated until this ticket resolves), so a "yes" here needs no interface change.

## Answer

**Verdict: biasing ships — a user-maintained **Vocabulary** file fed to `WithPrompt` + carry, scoped honestly as a spelling/tokenization nudge.** The spec includes it; the known-limitation boundary is part of the decision, not an afterthought.

Engine-capability facts (looked up, verified against whisper.cpp v1.8.5 — the exact native revision vendored by Whisper.net 1.9.1): [research/prompt-biasing-facts.md](../research/prompt-biasing-facts.md).

### 1. Scope: what biasing does and does not do

- Ticket 13's smoke test on the shipped engine is the basis: the prompt fixes split/joined/uncapitalized technical terms (`database_url`, `WebSocket`, `API Gateway` — the exact jargon-clip failure modes) but does **not** fix acoustically hard words ("red replica" persists). The spec must state this boundary: biasing nudges spelling and tokenization of listed terms; it is not acoustic correction.
- GBNF `WithGrammar` ruled out: a vocabulary grammar constrains all decoded output, incompatible with free-form dictation.
- Per-session hints ruled out for v1: they need a selection UI or per-app profiles nothing in a personal single-user workflow demands. Ticket 08's `vocabularyBias` parameter remains the seam — and this ticket **populates** it (see 5).

### 2. The artifact: a hand-maintained plain-text file

- Path: `%LOCALAPPDATA%\stt\vocabulary.txt` — a spec-documented convention, **not** a config key. Ticket 07 stands unamended; restart-to-apply matches its read-once-at-startup philosophy.
- Format: one term per line, exactly as it should be spelled; `#` comment lines ignored; lines assembled into a single prompt string (join convention is a code constant).
- Seeded on first run with a comment header (consistent with ticket 07's write-config-once behavior). Missing or empty file → no prompt, default decode, no warning, no tray notification.
- Who maintains it: the user, by hand. When a term misbehaves, add or remove a line; restart. No in-app edit surface in v1.

### 3. Size limit: the 224-token cap, guidance not enforcement

- The engine caps prompts at effectively **224 tokens** (`max_prompt_ctx = min(n_max_text_ctx, n_text_ctx/2)`, `n_text_ctx` = 448). Overflow is never an error: with carry, truncate-to-last-223 + a whisper.cpp log warning; **without carry, silent** — the prompt's head is simply dropped.
- No quantitative size-vs-accuracy guidance exists in any source found. Guidance in the spec: keep the list small — target ≤~100 tokens (roughly 60–80 short terms).
- Enforcement: none beyond a startup line in the rotating event log (ticket 09) if the file exceeds ~1500 chars — a rough proxy for the cap. No app-side truncation: silently altering the user's hand-maintained file is worse than the engine's own honest truncate-and-warn.

### 4. Carry on: `WithCarryInitialPrompt(true)` as a code constant

- Without carry, the prompt sits at the head of the rolling context and is evicted after ~223 transcript tokens accumulate (~2 decode windows ≈ the first minute of speech) — biasing would die mid-session, and ticket 05 set no session-length cap. Community-confirmed: terms in later windows render correctly only with carry.
- With carry, the prompt re-inserts at the head of every 30 s window. Cost is bounded (re-decode of ≤223 decoder tokens per window; ticket 13's RTF is encoder-dominated). The documented repetition/hallucination risk scales with prompt *length* — a ≤~100-token list leaves ≥124 tokens of rolling-context budget, keeping it low.
- Ships as a **code constant, not a config key** (a decode internal, like ticket 06's insertion internals).
- **Fallback trigger**: if ticket 16's A/B shows repetition loops or hallucination with carry on a long clip, drop to initial-only.

### 5. Wiring: the app owns the Vocabulary

- The app reads the file at startup, assembles the prompt string, and passes it through ticket 08's existing `vocabularyBias` interface parameter; the local backend adapter applies `WithPrompt` + carry. The contract stays engine-agnostic — a future cloud backend maps or ignores the hint per its capability (best-effort, per ticket 08; OpenAI has a `prompt` param, Azure batch has none).
- The backend adapter never reads the file itself: user-facing config stays out of the backend contract.

### 6. Known risks the spec must record

- **Turbo tokenizer divergence**: whisper.cpp encodes prompt text by greedy longest-match, not BPE, and the divergence is documented specifically on large-v3-turbo ("nameservers" → "names of us"). Some terms can get *worse* with biasing. Maintenance discipline: if validation shows a term backfiring, remove that line.
- **Unspoken-terms risk**: keyword-style lists can cause terms the speaker never said to appear (OpenAI's documented warning).
- Both `WithPrompt` and `WithCarryInitialPrompt` carry Whisper.net's `[EXPERIMENTAL]` flag with no documented rationale; ticket 13 smoke-tested `WithPrompt` (no crash, expected effect), and the historical non-ASCII marshalling bug is fixed in 1.9.1 (PR #447).

### 7. Downstream consequences

- **Ticket 08**: `vocabularyBias` parameter populated (app → backend); no contract change.
- **Ticket 07**: unchanged — no new config keys.
- **Ticket 16**: scope note appended — A/B prompt-on/off × carry-on/off on the jargon clip plus one long clip (past the ~2-window eviction point), with an explicit repetition-loop check; the fallback trigger above lives there. Reference texts stay Written Form (ticket 12).
- **Tickets 04/11**: unaffected — decode defaults (greedy) unchanged; biasing is orthogonal.
- **Spec**: gains a Vocabulary section (path, format, maintenance, size guidance) and two known-limitation entries (acoustic boundary; turbo tokenizer divergence / unspoken-terms risk).

### Assets

- Engine facts: [research/prompt-biasing-facts.md](../research/prompt-biasing-facts.md) (whisper.cpp v1.8.5 = Whisper.net 1.9.1's vendored native; cap, carry semantics, eviction, turbo divergence, all source-cited)
