# Define the accuracy validation approach

Type: grilling
Status: open

## Question

What does "good enough" accuracy mean for this tool, and how is it validated? Define the test corpus (phrases/utterances: names, technical terms, numbers/dates, code-switching, long-form), the reference-text discipline, and the pass criteria — per-clip WER thresholds, or spot-check by ear? How the criteria interact with ticket 13's verification numbers and with ticket 12's number/date formatting decisions (spoken-form normalization affects reference text). Resolve in a grilling session; the spec's validation section assembles from it.

Settled by [Decide number and date formatting policy](12-number-date-formatting.md): the shipped policy is written-form normalization verbatim — reference texts for numbers, dates, and currency must be written in written form, or the numbers clip scores a phantom ~45% WER (its spoken-form reference measured 44.7% in ticket 10 despite perfect recognition).
