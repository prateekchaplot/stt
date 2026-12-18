# Decide number and date formatting policy

Type: grilling
Status: resolved

## Question

Measurement showed Whisper normalizes spoken numbers, dates, and currency into written form ("March 3, 2025", "$12,456.75") rather than spoken form ("March the third", "twelve thousand four hundred..."). Is written-form normalization the behavior the spec ships as the default — and does the user want any post-processing or a config knob (spoken form preserved, locale-specific formats, currency styles)? Surfaced by [Measure candidate models on the target machine](10-model-measurement.md). Resolve in a grilling session.

## Answer

Settled in a grilling session (2026-12-19); all four questions answered with the recommended option.

1. **Default and only output policy — written-form normalization, verbatim.** The transcript is exactly what the **Transcription Backend** produced: numbers, dates, currency in written form ("March 3, 2025", "$12,456.75", "447-2913"), with no transformation between **Batch Transcription** and **Insertion**. Rationale: standard dictation behavior; ticket 10 measured recognition on the numbers clip as essentially perfect (its 44.7% WER was formatting only); the alternative is not reliably achievable.
2. **No spoken-form mode** — not a config knob, not a post-processing pass, not a roadmap item. The model collapses distinct spoken forms of the same value ("twenty fifteen" / "two thousand fifteen" → "2015"), so spoken wording cannot be recovered from output; whisper.cpp/Whisper.net expose no flag to disable normalization (whisper.cpp discussion #1886), and the Python `suppress_tokens` digit-blocking hack is unreliable and was never shipped as an option. The spec documents this as a known limitation.
3. **No post-processing, no config keys.** No locale date formats, currency styles, or number-convention knobs; ticket 07's config surface stands unamended. Ticket 08's backend interface is the seam where a future formatting pass would live if ever wanted.
4. **English written conventions, no localization in v1.** The engine outputs English conventions regardless of Windows regional settings; accepted verbatim. Stress scenarios probed — phone numbers (written form helps), letter/underscore spellings (a vocabulary problem for ticket 15, not formatting), locale conventions — surfaced no counter-case.
5. **Consequence for ticket 16**: accuracy-validation reference texts must be written in written form; the numbers clip's current spoken-form reference would score a phantom ~45% WER. Cross-reference added to ticket 16.

Glossary: **Written Form** term added to `GLOSSARY.md`.