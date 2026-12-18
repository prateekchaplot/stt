## Agent skills

### Issue tracker

Issues live as local markdown files under `.scratch/<feature>/` in this repo. See `docs/agents/issue-tracker.md`.

### Triage labels

The five canonical triage roles, used as-is: `needs-triage`, `needs-info`, `ready-for-agent`, `ready-for-human`, `wontfix`. See `docs/agents/triage-labels.md`.

### Domain docs

Single-context: one `GLOSSARY.md` and `docs/adr/` at the repo root. See `docs/agents/domain.md`.

## Communication

Be precise. Sacrifice grammar for brevity: short, direct sentences over polished prose. Cut filler, hedging, and pleasantries. Accuracy matters more than style.

## Commits

Never commit or push without explicit approval. When enough work is done to warrant a commit, suggest it with a proposed message and wait for the go-ahead. Use conventional commit format: `type(scope): summary` (e.g. `feat:`, `fix:`, `docs:`, `refactor:`).