using Whisper.net.LibraryLoader;

namespace Stt.Backend;

/// <summary>
/// Explicit runtime pinning for the local Whisper.net backend. The requested runtime is the
/// only one placed in RuntimeLibraryOrder, and the loaded runtime must match it; there is no
/// silent fallback to another shipped runtime.
/// </summary>
public static class WhisperRuntimePin
{
    public static void Pin(RuntimeLibrary runtime) =>
        RuntimeOptions.RuntimeLibraryOrder = new List<RuntimeLibrary> { runtime };

    public static void EnsureLoaded(RuntimeLibrary requested, RuntimeLibrary? loaded)
    {
        if (loaded is null)
        {
            throw new TranscriptionModelLoadException(
                $"runtime {requested} was not proven loaded");
        }

        if (loaded != requested)
        {
            throw new TranscriptionModelLoadException(
                $"requested runtime {requested} but loaded {loaded}; no silent fallback");
        }
    }
}
