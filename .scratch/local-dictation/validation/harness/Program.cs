// Ticket 07 validation harness: extends research/whispernet-harness/Program.cs.
//
// Runs the shipped configuration: Whisper.net 1.9.1, pinned fp16 GGUF turbo,
// CUDA12 runtime (no silent fallback), greedy decode, VAD toggled explicitly
// (default on, silero threshold 0.5, WhisperVadFactory/WhisperVadProcessor via
// separate ggml-silero-v6.2.0.bin model). Also supports prompt/carry arms.
//
// Usage:
//   ValidationHarness --manifest <validation manifest.json> --out <results.json>
//       [--model <ggml path>] [--vad on|off] [--vad-model <silero path>]
//       [--vad-threshold 0.5] [--beam greedy|5] [--threads <n>]
//       [--prompt <text> | --vocabulary <vocabulary.txt>] [--carry on|off]
//       [--expected-model-sha256 <hash|none>] [--expected-vad-sha256 <hash|none>]

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

const string PinnedModelSha256 = "1fc70f774d38eb169993ac391eea357ef47c88757ef72ee5943879b7e8e2bc69";
const string PinnedVadSha256 = "2aa269b785eeb53a82983a20501ddf7c1d9c48e33ab63a41391ac6c9f7fb6987";

var outPath = GetArg(args, "--out") ?? "results/run.json";
try
{
    await RunAsync(args, outPath);
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine($"[error] {ex.Message}");
    try
    {
        var full = Path.GetFullPath(outPath);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        var errorRun = new
        {
            Harness = "whispernet-validation-harness/1.0",
            Errors = new[] { ex.Message },
            Model = GetArg(args, "--model"),
            VadEnabled = (GetArg(args, "--vad") ?? "on").ToLowerInvariant() != "off",
            TimestampUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
        };
        File.WriteAllText(full, JsonSerializer.Serialize(errorRun, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch { /* best effort error record */ }
    return 1;
}

static async Task RunAsync(string[] args, string outPath)
{
    using var _log = LogProvider.AddConsoleLogging(WhisperLogLevel.Debug);

    var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    var modelPath = GetArg(args, "--model")
        ?? Environment.GetEnvironmentVariable("STT_MODEL_PATH")
        ?? Path.Combine(localAppData, "stt", "models", "ggml-large-v3-turbo.bin");
    modelPath = Environment.ExpandEnvironmentVariables(modelPath);
    var vadModelPath = GetArg(args, "--vad-model")
        ?? Environment.GetEnvironmentVariable("STT_VAD_MODEL_PATH")
        ?? Path.Combine(localAppData, "stt", "models", "ggml-silero-v6.2.0.bin");
    vadModelPath = Environment.ExpandEnvironmentVariables(vadModelPath);
    var manifestPath = GetArg(args, "--manifest") ?? GetArg(args, "--clips")
        ?? throw new ArgumentException("--manifest <validation manifest.json> is required");
    var beamArg = GetArg(args, "--beam") ?? "greedy";
    var threadsArg = GetArg(args, "--threads");
    var vadArg = (GetArg(args, "--vad") ?? "on").ToLowerInvariant();
    if (vadArg is not ("on" or "off")) throw new ArgumentException("--vad must be on or off");
    var vadEnabled = vadArg == "on";
    var vadThreshold = ParseFloat(GetArg(args, "--vad-threshold") ?? "0.5");
    var carryArg = (GetArg(args, "--carry") ?? "off").ToLowerInvariant();
    if (carryArg is not ("on" or "off")) throw new ArgumentException("--carry must be on or off");
    var carryRequested = carryArg == "on";
    var expectedModelSha = (GetArg(args, "--expected-model-sha256") ?? PinnedModelSha256);
    var expectedVadSha = (GetArg(args, "--expected-vad-sha256") ?? PinnedVadSha256);

    string? promptText = GetArg(args, "--prompt");
    var vocabularyPath = GetArg(args, "--vocabulary");
    if (promptText is not null && vocabularyPath is not null)
        throw new ArgumentException("pass either --prompt or --vocabulary, not both");
    if (vocabularyPath is not null)
    {
        var terms = File.ReadAllLines(vocabularyPath, Encoding.UTF8)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToList();
        promptText = terms.Count > 0 ? string.Join(", ", terms) + "." : null;
    }
    if (carryRequested && promptText is null)
        throw new ArgumentException("--carry on requires --prompt or --vocabulary");
    var carry = promptText is not null && carryRequested;

    if (!File.Exists(modelPath)) throw new FileNotFoundException("model not found", modelPath);
    if (vadEnabled && !File.Exists(vadModelPath))
        throw new FileNotFoundException(
            "VAD model not found. Manual provisioning required: " +
            "ggml-silero-v6.2.0.bin (885,098 bytes, sha256 " + PinnedVadSha256 + ") from " +
            "https://huggingface.co/ggml-org/whisper-vad/resolve/main/ggml-silero-v6.2.0.bin " +
            "to %LOCALAPPDATA%\\stt\\models\\ or --vad-model", vadModelPath);

    // CUDA 12 only: a failed Cuda12 load must not silently fall back to CPU.
    RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda12];

    var manifestDir = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
    var clips = LoadClips(manifestPath, manifestDir);
    if (clips.Count == 0) throw new InvalidOperationException("manifest has no clips");
    var missingWavs = clips.Where(c => !File.Exists(c.Wav)).Select(c => $"{c.Name}: {c.Wav}").ToList();
    if (missingWavs.Count > 0)
        throw new InvalidOperationException("missing WAV files (local-only audio must be generated/recorded first): " + string.Join("; ", missingWavs));

    // ---------------------------------------------------------------- model load
    var modelSha = await Sha256FileAsync(modelPath);
    var modelMatchesPinned = string.Equals(modelSha, PinnedModelSha256, StringComparison.OrdinalIgnoreCase);
    if (!string.Equals(expectedModelSha, "none", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(modelSha, expectedModelSha, StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"model SHA-256 mismatch: got {modelSha}, expected {expectedModelSha}");

    string? vadSha = null;
    long? vadBytes = null;
    if (vadEnabled)
    {
        vadSha = await Sha256FileAsync(vadModelPath);
        vadBytes = new FileInfo(vadModelPath).Length;
        if (!string.Equals(expectedVadSha, "none", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(vadSha, expectedVadSha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"VAD model SHA-256 mismatch: got {vadSha}, expected {expectedVadSha}");
    }

    using var gpu = GpuMon.Start();

    Console.WriteLine($"[load] model={modelPath}");
    Console.WriteLine($"[load] sha256={modelSha} pinned_fp16={modelMatchesPinned}");
    var sw = Stopwatch.StartNew();
    using var factory = WhisperFactory.FromPath(modelPath);
    var fromPathS = sw.Elapsed.TotalSeconds;
    var loadedLib = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
    if (!string.Equals(loadedLib, "Cuda12", StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException($"CUDA12 runtime did not load (loaded={loadedLib}); refusing silent fallback");

    // VAD (Whisper.net 1.9.1 separate silero processor; threshold via builder, rest defaults).
    WhisperVadFactory? vadFactory = null;
    WhisperVadProcessor? vadProcessor = null;
    double? vadBuildS = null;
    if (vadEnabled)
    {
        Console.WriteLine($"[vad] model={vadModelPath}");
        Console.WriteLine($"[vad] sha256={vadSha} bytes={vadBytes} threshold={vadThreshold}");
        var swVad = Stopwatch.StartNew();
        vadFactory = WhisperVadFactory.FromPath(vadModelPath);
        vadProcessor = vadFactory.CreateBuilder().WithThreshold((float)vadThreshold).Build();
        vadBuildS = swVad.Elapsed.TotalSeconds;
        Console.WriteLine($"[vad] build {vadBuildS:F2}s");
    }
    using var _vadFactory = vadFactory;
    using var _vadProcessor = vadProcessor;

    sw.Restart();
    var processor = BuildProcessor(factory, beamArg, promptText, carry, threadsArg);
    var buildS = sw.Elapsed.TotalSeconds;
    loadedLib = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
    Console.WriteLine($"[load] FromPath {fromPathS:F2}s, Build {buildS:F2}s, runtime loaded: {loadedLib}");
    Console.WriteLine($"[config] vad={(vadEnabled ? "on" : "off")} prompt={(promptText is null ? "off" : "on")} carry={(carry ? "on" : "off")} beam={beamArg}");

    // ---------------------------------------------------------------- clip suite
    var results = new Dictionary<string, ClipResult>();
    foreach (var clip in clips)
    {
        var audio = Wav.Load16kMonoFloat32(clip.Wav);
        var durationS = clip.DurationS > 0 ? clip.DurationS : audio.Length / 16000.0;
        var entry = new ClipResult { DurationS = Math.Round(durationS, 2) };

        foreach (var pass in new[] { "cold", "warm" })
        {
            var t0 = Environment.TickCount64;
            var swClip = Stopwatch.StartNew();

            float[] transcriptionAudio = audio;
            int? vadSegments = null;
            double? vadSpeechS = null;
            double? vadDetectS = null;

            if (vadEnabled)
            {
                vadProcessor!.ResetState();
                var swDetect = Stopwatch.StartNew();
                var segments = await vadProcessor.DetectSpeechAsync((ReadOnlyMemory<float>)audio, CancellationToken.None);
                swDetect.Stop();
                vadDetectS = swDetect.Elapsed.TotalSeconds;
                var trimmed = new List<float>();
                foreach (var seg in segments)
                {
                    var start = (int)Math.Clamp(Math.Floor(seg.Start.TotalSeconds * 16000.0), 0, audio.Length);
                    var end = (int)Math.Clamp(Math.Ceiling(seg.End.TotalSeconds * 16000.0), 0, audio.Length);
                    if (end <= start) continue;
                    trimmed.AddRange(audio[start..end]);
                }
                transcriptionAudio = trimmed.ToArray();
                vadSegments = segments.Count;
                vadSpeechS = transcriptionAudio.Length / 16000.0;
            }

            var sb = new StringBuilder();
            var segCount = 0;
            var probSum = 0f;
            var processCalled = transcriptionAudio.Length > 0;
            double? transcribeS = null;
            if (processCalled)
            {
                var swTranscribe = Stopwatch.StartNew();
                await foreach (var seg in processor.ProcessAsync(transcriptionAudio))
                {
                    sb.Append(seg.Text);
                    segCount++;
                    probSum += seg.Probability;
                }
                swTranscribe.Stop();
                transcribeS = swTranscribe.Elapsed.TotalSeconds;
            }
            swClip.Stop();
            var wall = swClip.Elapsed.TotalSeconds;
            var peakVram = gpu.PeakVramMb(t0, Environment.TickCount64);

            entry.Set(pass, wall, durationS, peakVram,
                Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0);
            if (pass == "warm")
            {
                entry.Text = sb.ToString().Trim();
                entry.Segments = segCount;
                entry.AvgProb = segCount > 0 ? probSum / segCount : 0f;
                entry.VadSegments = vadSegments;
                entry.VadSpeechS = vadSpeechS.HasValue ? Math.Round(vadSpeechS.Value, 3) : null;
                entry.VadDetectWarmS = vadDetectS.HasValue ? Math.Round(vadDetectS.Value, 4) : null;
                entry.TranscribeWarmS = transcribeS.HasValue ? Math.Round(transcribeS.Value, 4) : null;
                entry.ProcessCalled = processCalled;
            }
            Console.WriteLine($"[{clip.Name}/{pass}] {wall:F2}s  vram={peakVram:F0}MB  segs={segCount}  vadSegs={vadSegments?.ToString() ?? "n/a"}  speechS={vadSpeechS?.ToString("F2") ?? "n/a"}");
        }
        results[clip.Name] = entry;
    }

    // ---------------------------------------------------------------- output
    var run = new RunResult
    {
        Harness = "whispernet-validation-harness/1.0",
        Model = modelPath,
        ModelSha256 = modelSha,
        ModelBytes = new FileInfo(modelPath).Length,
        ModelSha256MatchesPinnedFp16 = modelMatchesPinned,
        RuntimeForced = RuntimeLibrary.Cuda12.ToString(),
        RuntimeLoaded = loadedLib,
        Beam = beamArg,
        Threads = threadsArg ?? "default",
        Language = "en",
        WhisperNetVersion = typeof(WhisperFactory).Assembly.GetName().Version?.ToString(),
        ModelLoad = new LoadTimes
        {
            FromPathS = Math.Round(fromPathS, 2),
            BuildS = Math.Round(buildS, 2),
            TotalS = Math.Round(fromPathS + buildS, 2),
        },
        VadEnabled = vadEnabled,
        VadModel = vadEnabled ? vadModelPath : null,
        VadModelSha256 = vadSha,
        VadModelBytes = vadBytes,
        VadThreshold = vadEnabled ? vadThreshold : null,
        VadBuildS = vadBuildS.HasValue ? Math.Round(vadBuildS.Value, 2) : null,
        PromptEnabled = promptText is not null,
        Prompt = promptText,
        Carry = carry,
        ConfigUsed = new ConfigUsed
        {
            BackendRuntime = "cuda",
            Language = "en",
            Beam = beamArg,
            Sampling = beamArg == "greedy" ? "greedy" : "beam",
            VadEnabled = vadEnabled,
            VadThreshold = vadEnabled ? vadThreshold : null,
            PromptEnabled = promptText is not null,
            VocabularyBias = promptText,
            CarryInitialPrompt = carry,
            Threads = threadsArg ?? "default",
        },
        Environment = new EnvInfo
        {
            DotnetVersion = Environment.Version.ToString(),
            OsVersion = Environment.OSVersion.VersionString,
            MachineName = Environment.MachineName,
            WhisperNetVersion = typeof(WhisperFactory).Assembly.GetName().Version?.ToString(),
            RuntimeForced = RuntimeLibrary.Cuda12.ToString(),
            RuntimeLoaded = loadedLib,
            CudaRuntimeOnPath = FindOnPath("cudart64_12.dll"),
            CommandLine = string.Join(" ", args),
            TimestampUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
        },
        Clips = results,
        Gpu = gpu.Summary(),
        RamPeakRssMb = Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0),
        DotnetVersion = Environment.Version.ToString(),
        OsVersion = Environment.OSVersion.VersionString,
        Errors = new List<string>(),
    };

    var totalDur = results.Values.Sum(c => c.DurationS);
    var totalWarm = results.Values.Sum(c => c.WallWarmS);
    Console.WriteLine($"[overall] warm RTF {totalWarm / totalDur:F4} ({totalWarm:F1}s for {totalDur:F0}s audio)");
    Console.WriteLine($"[overall] runtime {loadedLib}, vad={(vadEnabled ? "on" : "off")}");

    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
    File.WriteAllText(outPath, JsonSerializer.Serialize(run, new JsonSerializerOptions
    {
        WriteIndented = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    }));
    Console.WriteLine($"[out] {Path.GetFullPath(outPath)}");
}

static WhisperProcessor BuildProcessor(WhisperFactory factory, string beam, string? prompt, bool carry, string? threads)
{
    var builder = factory.CreateBuilder().WithLanguage("en");
    if (threads is not null) builder = builder.WithThreads(int.Parse(threads, CultureInfo.InvariantCulture));
    if (beam == "greedy") builder = builder.WithGreedySamplingStrategy();
    else builder = builder.WithBeamSearchSamplingStrategy(b => b.WithBeamSize(int.Parse(beam, CultureInfo.InvariantCulture)));
    if (prompt is not null)
    {
        builder = builder.WithPrompt(prompt);
        if (carry) builder = builder.WithCarryInitialPrompt(true);
    }
    return builder.Build();
}

static List<Clip> LoadClips(string manifestPath, string manifestDir)
{
    using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath, Encoding.UTF8));
    var root = doc.RootElement;
    var clips = new List<Clip>();
    if (root.TryGetProperty("clips", out var clipsEl))
    {
        if (clipsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var c in clipsEl.EnumerateArray())
                clips.Add(ParseClip(c, null, manifestDir));
        }
        else if (clipsEl.ValueKind == JsonValueKind.Object)
        {
            foreach (var prop in clipsEl.EnumerateObject())
                clips.Add(ParseClip(prop.Value, prop.Name, manifestDir));
        }
        return clips;
    }
    // Legacy research manifest: { name: { wav, duration_s, reference } }
    foreach (var prop in root.EnumerateObject())
        clips.Add(ParseClip(prop.Value, prop.Name, manifestDir));
    return clips;
}

static Clip ParseClip(JsonElement el, string? nameFromKey, string manifestDir)
{
    string? GetStr(params string[] names)
    {
        foreach (var n in names)
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String)
                return v.GetString();
        return null;
    }
    double GetNum(string[] names)
    {
        foreach (var n in names)
            if (el.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number)
                return v.GetDouble();
        return 0;
    }
    var name = GetStr("name", "id") ?? nameFromKey ?? Guid.NewGuid().ToString("N");
    var wav = GetStr("wav") ?? throw new InvalidOperationException($"clip {name}: missing wav");
    if (!Path.IsPathRooted(wav)) wav = Path.GetFullPath(Path.Combine(manifestDir, wav));
    var duration = GetNum(["duration_s", "DurationS"]);
    return new Clip(name, wav, duration);
}

static string? FindOnPath(string fileName)
{
    var path = Environment.GetEnvironmentVariable("PATH") ?? "";
    foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
    {
        try
        {
            var candidate = Path.Combine(dir.Trim(), fileName);
            if (File.Exists(candidate)) return candidate;
        }
        catch { /* ignore malformed PATH entries */ }
    }
    return null;
}

static float ParseFloat(string s) => float.Parse(s, CultureInfo.InvariantCulture);

static string? GetArg(string[] args, string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static async Task<string> Sha256FileAsync(string path)
{
    using var sha = SHA256.Create();
    await using var fs = File.OpenRead(path);
    var hash = await sha.ComputeHashAsync(fs);
    return Convert.ToHexString(hash).ToLowerInvariant();
}

sealed class Clip(string name, string wav, double durationS)
{
    public string Name { get; } = name;
    public string Wav { get; } = wav;
    public double DurationS { get; } = durationS;
}

sealed class ClipResult
{
    public double DurationS { get; set; }
    public double WallColdS { get; set; }
    public double WallWarmS { get; set; }
    public double RtfCold { get; set; }
    public double RtfWarm { get; set; }
    public double PeakVramMbCold { get; set; }
    public double PeakVramMbWarm { get; set; }
    public double RamRssMbCold { get; set; }
    public double RamRssMbWarm { get; set; }
    public string? Text { get; set; }
    public int Segments { get; set; }
    public float AvgProb { get; set; }
    public int? VadSegments { get; set; }
    public double? VadSpeechS { get; set; }
    public double? VadDetectWarmS { get; set; }
    public double? TranscribeWarmS { get; set; }
    public bool? ProcessCalled { get; set; }

    public void Set(string pass, double wall, double dur, double vram, double rss)
    {
        if (pass == "cold") { WallColdS = Math.Round(wall, 2); RtfCold = Math.Round(wall / dur, 4); PeakVramMbCold = Math.Round(vram); RamRssMbCold = Math.Round(rss); }
        else { WallWarmS = Math.Round(wall, 2); RtfWarm = Math.Round(wall / dur, 4); PeakVramMbWarm = Math.Round(vram); RamRssMbWarm = Math.Round(rss); }
    }
}

sealed class LoadTimes
{
    public double FromPathS { get; set; }
    public double BuildS { get; set; }
    public double TotalS { get; set; }
}

sealed class ConfigUsed
{
    public string BackendRuntime { get; set; }
    public string Language { get; set; }
    public string Beam { get; set; }
    public string Sampling { get; set; }
    public bool VadEnabled { get; set; }
    public double? VadThreshold { get; set; }
    public bool PromptEnabled { get; set; }
    public string? VocabularyBias { get; set; }
    public bool CarryInitialPrompt { get; set; }
    public string Threads { get; set; }
}

sealed class EnvInfo
{
    public string? DotnetVersion { get; set; }
    public string? OsVersion { get; set; }
    public string? MachineName { get; set; }
    public string? WhisperNetVersion { get; set; }
    public string? RuntimeForced { get; set; }
    public string? RuntimeLoaded { get; set; }
    public string? CudaRuntimeOnPath { get; set; }
    public string? CommandLine { get; set; }
    public string? TimestampUtc { get; set; }
}

sealed class RunResult
{
    public string Harness { get; set; }
    public string Model { get; set; }
    public string ModelSha256 { get; set; }
    public long ModelBytes { get; set; }
    public bool ModelSha256MatchesPinnedFp16 { get; set; }
    public string RuntimeForced { get; set; }
    public string RuntimeLoaded { get; set; }
    public string Beam { get; set; }
    public string Threads { get; set; }
    public string Language { get; set; }
    public string? WhisperNetVersion { get; set; }
    public string? DotnetVersion { get; set; }
    public string? OsVersion { get; set; }
    public LoadTimes ModelLoad { get; set; }
    public bool VadEnabled { get; set; }
    public string? VadModel { get; set; }
    public string? VadModelSha256 { get; set; }
    public long? VadModelBytes { get; set; }
    public double? VadThreshold { get; set; }
    public double? VadBuildS { get; set; }
    public bool PromptEnabled { get; set; }
    public string? Prompt { get; set; }
    public bool Carry { get; set; }
    public ConfigUsed ConfigUsed { get; set; }
    public EnvInfo Environment { get; set; }
    public Dictionary<string, ClipResult> Clips { get; set; } = new();
    public GpuSummary? Gpu { get; set; }
    public double RamPeakRssMb { get; set; }
    public List<string> Errors { get; set; } = new();
}

sealed class GpuSample(long tickMs, double memMb, double utilPct, int smMhz, int tempC, double powerW)
{
    public long TickMs { get; } = tickMs;
    public double MemMb { get; } = memMb;
    public double UtilPct { get; } = utilPct;
    public int SmMhz { get; } = smMhz;
    public int TempC { get; } = tempC;
    public double PowerW { get; } = powerW;
}

sealed class GpuSummary
{
    public int Samples { get; set; }
    public double PeakVramMb { get; set; }
    public double AvgVramMb { get; set; }
    public int? SmClockAvgMhz { get; set; }
    public int? TempMaxC { get; set; }
    public double? PowerAvgW { get; set; }
    public double? UtilAvgPct { get; set; }
    public string? Error { get; set; }
}

/// Polls nvidia-smi at 200 ms; records (tick, mem, util, clock, temp, power).
sealed class GpuMon : IDisposable
{
    private readonly Process? _proc;
    private readonly List<GpuSample> _samples = new();
    private readonly object _lock = new();
    private string? _error;

    private GpuMon(Process? proc, string? error)
    {
        _proc = proc;
        _error = error;
        if (proc is not null) _ = Task.Run(() => PumpAsync(proc));
    }

    public static GpuMon Start(int intervalMs = 200)
    {
        try
        {
            var psi = new ProcessStartInfo(
                "nvidia-smi",
                $"--query-gpu=memory.used,utilization.gpu,clocks.sm,temperature.gpu,power.draw --format=csv,noheader,nounits -lms={intervalMs}")
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            var proc = Process.Start(psi) ?? throw new InvalidOperationException("nvidia-smi did not start");
            return new GpuMon(proc, null);
        }
        catch (Exception e)
        {
            return new GpuMon(null, e.Message);
        }
    }

    private async Task PumpAsync(Process proc)
    {
        try
        {
            string? line;
            while ((line = await proc.StandardOutput.ReadLineAsync()) is not null)
            {
                var p = line.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                if (p.Length < 5) continue;
                if (!double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var mem)) continue;
                double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var util);
                int.TryParse(p[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var clock);
                int.TryParse(p[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out var temp);
                double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var power);
                lock (_lock) _samples.Add(new GpuSample(Environment.TickCount64, mem, util, clock, temp, power));
            }
        }
        catch (Exception e)
        {
            lock (_lock) _error = e.Message;
        }
    }

    public double PeakVramMb(long t0Tick, long t1Tick)
    {
        lock (_lock)
        {
            double peak = 0;
            foreach (var s in _samples)
                if (s.TickMs >= t0Tick && s.TickMs <= t1Tick && s.MemMb > peak) peak = s.MemMb;
            return peak;
        }
    }

    public GpuSummary Summary()
    {
        lock (_lock)
        {
            if (_samples.Count == 0) return new GpuSummary { Error = _error ?? "no samples" };
            var clocks = _samples.Where(s => s.SmMhz > 0).Select(s => s.SmMhz).ToList();
            return new GpuSummary
            {
                Samples = _samples.Count,
                PeakVramMb = Math.Round(_samples.Max(s => s.MemMb)),
                AvgVramMb = Math.Round(_samples.Average(s => s.MemMb)),
                SmClockAvgMhz = clocks.Count > 0 ? (int?)clocks.Average() : null,
                TempMaxC = _samples.Max(s => s.TempC) > 0 ? _samples.Max(s => s.TempC) : null,
                PowerAvgW = Math.Round(_samples.Average(s => s.PowerW), 1),
                UtilAvgPct = Math.Round(_samples.Average(s => s.UtilPct), 1),
                Error = _error,
            };
        }
    }

    public void Dispose()
    {
        try { _proc?.Kill(entireProcessTree: true); } catch { /* poller is best-effort */ }
        _proc?.Dispose();
    }
}

/// Minimal 16 kHz mono 16-bit PCM WAV reader (from research harness).
static class Wav
{
    public static float[] Load16kMonoFloat32(string path)
    {
        using var fs = File.OpenRead(path);
        using var br = new BinaryReader(fs);

        if (new string(br.ReadChars(4)) != "RIFF") throw new InvalidDataException($"{path}: not a RIFF file");
        br.ReadInt32();
        if (new string(br.ReadChars(4)) != "WAVE") throw new InvalidDataException($"{path}: not a WAVE file");

        short channels = 0; int sampleRate = 0; short bits = 0;
        byte[]? data = null;

        while (fs.Position < fs.Length)
        {
            var id = new string(br.ReadChars(4));
            var size = br.ReadInt32();
            switch (id)
            {
                case "fmt ":
                    var fmt = br.ReadBytes(size);
                    channels = BitConverter.ToInt16(fmt, 2);
                    sampleRate = BitConverter.ToInt32(fmt, 4);
                    bits = BitConverter.ToInt16(fmt, 14);
                    break;
                case "data":
                    data = br.ReadBytes(size);
                    break;
                default:
                    fs.Position += size + (size & 1);
                    break;
            }
        }

        if (channels != 1 || sampleRate != 16000 || bits != 16 || data is null)
            throw new InvalidDataException($"{path}: expected 16 kHz mono 16-bit PCM, got {sampleRate} Hz / {channels} ch / {bits} bit");

        var samples = new float[data.Length / 2];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = BitConverter.ToInt16(data, i * 2) / 32768f;
        return samples;
    }
}
