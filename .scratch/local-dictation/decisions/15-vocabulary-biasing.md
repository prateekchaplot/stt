# Decide vocabulary biasing for names and technical terms

Type: grilling
Status: open

## Question

Whisper-class engines can bias recognition toward known vocabulary via an initial prompt (whisper.cpp exposes it; verify exactly how ticket 04's chosen stack — Whisper.net — surfaces it). Does the spec include biasing for the user's names and technical terms, and if so: a static prompt baked into config, an editable word list, or per-session hints? How large can the prompt be before it costs accuracy or latency, and who maintains the vocabulary? Resolve in a grilling session; the engine-capability fact is looked up, not asked.
