# Hands-free Dictation

A Windows-only tool that turns spoken English into text inserted into whatever application the user is working in, so the user can type hands-free.

## Language

**Dictation Session**:
One bounded period of listening: it begins on a **Toggle**, ends on the next **Toggle** (or a silence rule), and its recorded audio is the unit handed to a **Transcription Backend**.
_Avoid_: recording, dictation run, capture

**Toggle**:
The global key action that starts or ends a **Dictation Session** — one press to start, a later press to stop.
_Avoid_: push-to-talk, wake word (different activation models, deliberately not chosen)

**Silence Rule**:
The condition under which a **Dictation Session** ends itself after sustained silence, without a **Toggle**; a session that ends with no speech at all produces no **Batch Transcription** and no **Insertion**.
_Avoid_: timeout, inactivity timer

**Batch Transcription**:
Converting a finished **Dictation Session**'s audio to text in one pass after the session ends, as opposed to producing text while the user speaks.
_Avoid_: live transcription, streaming, partial results

**Transcription Backend**:
The component that converts recorded audio to text. Local engines and future cloud engines are interchangeable implementations of one contract; the tool never depends on a specific engine.
_Avoid_: model, engine, ASR (name a specific engine only when meaning that engine, not the contract)

**Transcription Model**:
A selectable set of speech-recognition weights that a local **Transcription Backend** loads to convert audio to text; models differ in size, speed, accuracy, and hardware fit.
_Avoid_: model (bare), checkpoint, engine

**Hardware Report**:
The detected facts about the machine running the app — NVIDIA GPU, total VRAM, free disk, runtime status — used to decide which **Transcription Models** fit. The **Settings Window** presents them once rather than repeating them alongside each **Transcription Model**.
_Avoid_: laptop specs, system specs, device profile

**Reference Machine**:
The hardware configuration where a **Transcription Model**'s peak-VRAM and speed measurements were taken. Distinct from the **Hardware Report**, which describes the machine running the app; the **Settings Window** states a shared **Reference Machine** once and labels measurements explicitly when catalog entries differ.
_Avoid_: test machine, benchmark hardware (ambiguous with the detected machine)

**Insertion**:
Placing transcribed text into the **Focus App** as if the user had typed it.
_Avoid_: output, paste (paste is one possible mechanism, not the concept)

**Focus App**:
The application window holding keyboard focus at the moment of **Insertion**; the destination of dictated text.
_Avoid_: target app, active window (focus, not activation, is what matters)

**Insertion Failure**:
The outcome when an **Insertion** cannot place a **Dictation Session**'s transcript into the **Focus App**; the transcript is preserved for the user rather than discarded.
_Avoid_: failed dictation (the session may have transcribed fine — only the placement failed)

**Written Form**:
The shape of a transcript: numbers, dates, times, and currency expressed in standardized written conventions — digits, symbols, conventional date formats — rather than the spoken words. **Insertion** delivers Written Form only; preserving spoken form is a known limitation, not a mode.
_Avoid_: verbatim (the output is faithful to what was said, not to the words spoken), normalization mode (it is not switchable)

**Vocabulary**:
A user-maintained list of names and technical terms that biases a **Transcription Backend** toward correct spelling and tokenization of those terms. It nudges formatting; it does not fix acoustically misheard words.
_Avoid_: dictionary (implies definitions), hotwords (industry term for a different mechanism), word list (the file is a word list; the concept is the Vocabulary)

**Settings Window**:
The user-facing window where the user changes app preferences and maintains their **Vocabulary**.
_Avoid_: settings page, options dialog, preferences screen