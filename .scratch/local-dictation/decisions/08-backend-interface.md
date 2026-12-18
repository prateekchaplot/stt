# Define the transcription-backend interface contract

Type: grilling
Status: open
Blocked by: 04

## Question

What contract does the pluggable **Transcription Backend** expose so a local-only v1 never forces a redesign when a cloud engine arrives? Inputs (audio buffer/waveform, language hint, vocabulary bias), outputs (text; confidence or timing if cheap), sync vs async, error/timeout semantics, and anything a future cloud implementation would need that is easy to add now and painful later. Resolve in a grilling session.