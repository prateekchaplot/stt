# Define the config surface and format

Type: grilling
Status: claimed
Blocked by: 04

## Question

What does the user actually configure for a personal tool — hotkeys, microphone device, model and quantization, language, cloud-backend stub settings — where does config live (file format and location), and what are the sensible defaults for the target machine? Resolve in a grilling session.

## Comments

- From [Choose the insertion mechanism and fallbacks](06-insertion-decision.md) (resolved): config-knob candidates from the insertion decision — clipboard restore delay, typing-fallback chunk/batch size, and whether insertion mode is ever user-selectable. Weigh them here; the failure behavior itself (safety net, no auto-retry) is decided and not a knob.