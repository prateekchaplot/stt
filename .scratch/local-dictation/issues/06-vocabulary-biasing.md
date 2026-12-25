# 06: Vocabulary prompt biasing

**What to build:** A hand-maintained Vocabulary file biases the local Transcription Backend toward correct spelling and tokenization of names and technical terms. It is a spelling/tokenization nudge, not acoustic correction.

**Blocked by:** 02 — First Dictation Session to clipboard via local Transcription Backend

**Status:** closed

- [x] First run seeds `%LOCALAPPDATA%\stt\vocabulary.txt` with a comment header and never overwrites an existing file; missing or empty file produces no prompt, no warning, and no tray notification.
- [x] Vocabulary format is one term per line exactly as spelled; `#` comment lines are ignored; terms are joined into one prompt by a code constant (`", "` join plus trailing `.`, matching the ticket 07 validation harness); there is no join syntax, editor, or config key.
- [x] The app reads the file once at startup, assembles the prompt, and passes it as `vocabularyBias`; no terms means `null`; the backend adapter never reads the file. Changes apply on restart only.
- [x] When vocabulary bias is present, the local backend applies the prompt and the carry constant; when absent, it runs default decode. There is no app-side truncation.
- [x] A startup log line warns when the file exceeds roughly 1,500 characters as a token-size proxy, logging size/count only; logs never contain transcript text, audio, clipboard contents, or Vocabulary term text.
- [x] A manual demo with jargon terms shows listed terms nudged toward the Vocabulary spelling without changing Written Form behaviour; prompt/carry fallback remains subject to ticket 09 validation.
