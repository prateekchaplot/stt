# Decide number and date formatting policy

Type: grilling
Status: open

## Question

Measurement showed Whisper normalizes spoken numbers, dates, and currency into written form ("March 3, 2025", "$12,456.75") rather than spoken form ("March the third", "twelve thousand four hundred..."). Is written-form normalization the behavior the spec ships as the default — and does the user want any post-processing or a config knob (spoken form preserved, locale-specific formats, currency styles)? Surfaced by [Measure candidate models on the target machine](10-model-measurement.md). Resolve in a grilling session.