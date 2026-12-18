// Ticket 13 harness: verify the Whisper.net CUDA 12 path on the target machine.
//
// Protocol mirrors ticket 10 (bench.py): same 8 TTS clips, same references,
// cold+warm passes per clip, one fresh processor per process. VRAM via nvidia-smi
// polling (200 ms), RSS via GetCurrentProcess. Additionally:
//   - ONE resident processor serves all 16 sequential transcriptions
//     (the resident-backend assumption from ticket 04; issue #341/#57 risk).
//   - WithPrompt smoke test on a second processor (ticket 15 fact-pack item).
//
// Usage:
//   whispernet-harness --model <ggml path> --out <results json> [--beam 5|greedy]
//                      [--clips <clips.json>] [--prompt-test] [--prompt <text>]

using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Whisper.net;
using Whisper.net.LibraryLoader;
using Whisper.net.Logger;

// Debug logging: shows which runtime the loader picks and what CUDA does.
using var _log = LogProvider.AddConsoleLogging(WhisperLogLevel.Debug);

var modelPath = GetArg(args, "--model")
    ?? throw new ArgumentException("--model <ggml path> is required");
var outPath = GetArg(args, "--out") ?? "results/run.json";
var clipsPath = GetArg(args, "--clips")
    ?? @"C:\Users\prate\AppData\Local\Temp\opencode\stt-measure\clips.json";
var beamArg = GetArg(args, "--beam") ?? "5"; // "5" | "greedy"
var promptTest = args.Contains("--prompt-test");
var threadsArg = GetArg(args, "--threads"); // null = whisper.cpp default
var promptText = GetArg(args, "--prompt")
    ?? "Kubernetes, gRPC, Redis cache, WebSocket, OAuth2, DATABASE_URL, Let's Encrypt, microservices, read replica, ingress controller.";

if (!File.Exists(modelPath)) throw new FileNotFoundException("model not found", modelPath);

// CUDA 12 only in the runtime order: we are verifying the GPU path, and a
// failed Cuda12 load must not silently fall back to CPU. LoadedLibrary is the
// read-back proof of what actually got loaded.
RuntimeOptions.RuntimeLibraryOrder = [RuntimeLibrary.Cuda12];

// ---------------------------------------------------------------- manifest
var manifest = JsonSerializer.Deserialize<Dictionary<string, ClipManifest>>(
    File.ReadAllText(clipsPath, Encoding.UTF8),
    new JsonSerializerOptions { PropertyNameCaseInsensitive = true, PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower })
    ?? throw new InvalidOperationException("empty manifest");

var clips = manifest
    .Select(kv => new Clip(kv.Key, kv.Value.Wav, kv.Value.DurationS, kv.Value.Reference))
    .ToList();
if (clips.Any(c => c.DurationS <= 0 || !File.Exists(c.Wav)))
    throw new InvalidOperationException("manifest binding failed: missing duration or wav path");
foreach (var c in clips.Where(c => c.Reference is null).ToList())
{
    var parent = clips.FirstOrDefault(p => p.Name == c.Name.Replace("_silence", ""));
    if (parent is not null) c.Reference = parent.Reference;
}

// ---------------------------------------------------------------- gpu poller
using var gpu = GpuMon.Start();

// ---------------------------------------------------------------- model load
var sha256 = await Sha256FileAsync(modelPath);
Console.WriteLine($"[load] model={modelPath}");
Console.WriteLine($"[load] sha256={sha256}");

var sw = Stopwatch.StartNew();
using var factory = WhisperFactory.FromPath(modelPath);
var fromPathS = sw.Elapsed.TotalSeconds;

sw.Restart();
var processor = BuildProcessor(factory, beamArg, null, threadsArg);
var buildS = sw.Elapsed.TotalSeconds;
var loadedLib = RuntimeOptions.LoadedLibrary?.ToString() ?? "unknown";
Console.WriteLine($"[load] FromPath {fromPathS:F2}s, Build {buildS:F2}s, runtime loaded: {loadedLib}");

// ---------------------------------------------------------------- clip suite
// One resident processor, sequential transcriptions (the ticket-04 assumption).
var results = new Dictionary<string, ClipResult>();
foreach (var clip in clips)
{
    var audio = Wav.Load16kMonoFloat32(clip.Wav);
    var entry = new ClipResult { DurationS = clip.DurationS };

    foreach (var pass in new[] { "cold", "warm" })
    {
        var t0 = Environment.TickCount64;
        var swClip = Stopwatch.StartNew();
        var sb = new StringBuilder();
        var segCount = 0;
        var probSum = 0f;
        await foreach (var seg in processor.ProcessAsync(audio))
        {
            sb.Append(seg.Text);
            segCount++;
            probSum += seg.Probability;
        }
        swClip.Stop();
        var wall = swClip.Elapsed.TotalSeconds;
        var peakVram = gpu.PeakVramMb(t0, Environment.TickCount64);

        entry.Set(pass, wall, clip.DurationS, peakVram,
            Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0);
        if (pass == "warm")
        {
            entry.Text = sb.ToString().Trim();
            entry.Segments = segCount;
            entry.AvgProb = segCount > 0 ? probSum / segCount : 0f;
        }
        Console.WriteLine($"[{clip.Name}/{pass}] {wall:F2}s  vram={peakVram:F0}MB  segs={segCount}");
    }
    results[clip.Name] = entry;
}

// ---------------------------------------------------------------- prompt smoke test
object? promptSection = null;
if (promptTest)
{
    // Dispose the suite processor first so only one model is resident at a time.
    processor.Dispose();

    sw.Restart();
    var promptProcessor = BuildProcessor(factory, beamArg, promptText);
    var promptBuildS = sw.Elapsed.TotalSeconds;
    Console.WriteLine($"[prompt] processor built in {promptBuildS:F2}s");

    var pResults = new Dictionary<string, PromptClipResult>();
    foreach (var name in new[] { "cmd_short", "jargon_60" })
    {
        var clip = clips.First(c => c.Name == name);
        var audio = Wav.Load16kMonoFloat32(clip.Wav);
        var swClip = Stopwatch.StartNew();
        var t0 = Environment.TickCount64;
        var sb = new StringBuilder();
        await foreach (var seg in promptProcessor.ProcessAsync(audio)) sb.Append(seg.Text);
        swClip.Stop();
        pResults[name] = new PromptClipResult
        {
            WallS = Math.Round(swClip.Elapsed.TotalSeconds, 2),
            PeakVramMb = Math.Round(gpu.PeakVramMb(t0, Environment.TickCount64)),
            Text = sb.ToString().Trim(),
        };
        Console.WriteLine($"[prompt/{name}] {pResults[name].WallS:F2}s");
    }
    promptProcessor.Dispose();
    promptSection = new { buildS = Math.Round(promptBuildS, 2), prompt = promptText, clips = pResults };
}

// ---------------------------------------------------------------- output
var run = new RunResult
{
    Harness = "whispernet-harness/1.0",
    Model = modelPath,
    ModelSha256 = sha256,
    ModelBytes = new FileInfo(modelPath).Length,
    RuntimeForced = RuntimeLibrary.Cuda12.ToString(),
    RuntimeLoaded = loadedLib,
    Beam = beamArg,
    Threads = threadsArg ?? "default",
    WhisperNetVersion = typeof(WhisperFactory).Assembly.GetName().Version?.ToString(),
    ModelLoad = new LoadTimes
    {
        FromPathS = Math.Round(fromPathS, 2),
        BuildS = Math.Round(buildS, 2),
        TotalS = Math.Round(fromPathS + buildS, 2),
    },
    Clips = results,
    PromptTest = promptSection,
    Gpu = gpu.Summary(),
    RamPeakRssMb = Math.Round(Process.GetCurrentProcess().WorkingSet64 / 1024.0 / 1024.0),
    DotnetVersion = Environment.Version.ToString(),
    OsVersion = Environment.OSVersion.VersionString,
};

var overallWarm = results.Values.Sum(c => c.WallWarmS) / results.Values.Sum(c => c.DurationS);
Console.WriteLine($"[overall] warm RTF {overallWarm:F4} ({results.Values.Sum(c => c.WallWarmS):F1}s for {results.Values.Sum(c => c.DurationS):F0}s audio)");
Console.WriteLine($"[overall] peak vram {gpu.PeakVramMb(0, long.MaxValue):F0}MB, runtime {loadedLib}");

Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(outPath))!);
File.WriteAllText(outPath, JsonSerializer.Serialize(run, new JsonSerializerOptions
{
    WriteIndented = true,
    NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,
    DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
}));
Console.WriteLine($"[out] {Path.GetFullPath(outPath)}");

// ---------------------------------------------------------------- helpers
static WhisperProcessor BuildProcessor(WhisperFactory factory, string beam, string? prompt = null, string? threads = null)
{
    var builder = factory.CreateBuilder().WithLanguage("en");
    if (threads is not null) builder = builder.WithThreads(int.Parse(threads, CultureInfo.InvariantCulture));
    if (beam == "greedy") builder = builder.WithGreedySamplingStrategy();
    else builder = builder.WithBeamSearchSamplingStrategy(b => b.WithBeamSize(int.Parse(beam, CultureInfo.InvariantCulture)));
    if (prompt is not null) builder = builder.WithPrompt(prompt);
    return builder.Build();
}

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

sealed class ClipManifest
{
    public string Wav { get; set; } = "";
    public double DurationS { get; set; }
    public string? Reference { get; set; }
}

sealed class Clip(string name, string wav, double durationS, string? reference)
{
    public string Name { get; } = name;
    public string Wav { get; } = wav;
    public double DurationS { get; } = durationS;
    public string? Reference { get; set; } = reference;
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

    public void Set(string pass, double wall, double dur, double vram, double rss)
    {
        if (pass == "cold") { WallColdS = Math.Round(wall, 2); RtfCold = Math.Round(wall / dur, 4); PeakVramMbCold = Math.Round(vram); RamRssMbCold = Math.Round(rss); }
        else { WallWarmS = Math.Round(wall, 2); RtfWarm = Math.Round(wall / dur, 4); PeakVramMbWarm = Math.Round(vram); RamRssMbWarm = Math.Round(rss); }
    }
}

sealed class PromptClipResult
{
    public double WallS { get; set; }
    public double PeakVramMb { get; set; }
    public string? Text { get; set; }
}

sealed class LoadTimes
{
    public double FromPathS { get; set; }
    public double BuildS { get; set; }
    public double TotalS { get; set; }
}

sealed class RunResult
{
    public string Harness { get; set; }
    public string Model { get; set; }
    public string ModelSha256 { get; set; }
    public long ModelBytes { get; set; }
    public string RuntimeForced { get; set; }
    public string RuntimeLoaded { get; set; }
    public string Beam { get; set; }
    public string Threads { get; set; }
    public string? WhisperNetVersion { get; set; }
    public string? DotnetVersion { get; set; }
    public string? OsVersion { get; set; }
    public LoadTimes ModelLoad { get; set; }
    public Dictionary<string, ClipResult> Clips { get; set; } = new();
    public object? PromptTest { get; set; }
    public GpuSummary? Gpu { get; set; }
    public double RamPeakRssMb { get; set; }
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
    private readonly Task _pump;
    private readonly List<GpuSample> _samples = new();
    private readonly object _lock = new();
    private string? _error;

    private GpuMon(Process? proc, string? error)
    {
        _proc = proc;
        _error = error;
        _pump = proc is not null ? Task.Run(() => PumpAsync(proc)) : Task.CompletedTask;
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

/// Minimal 16 kHz mono 16-bit PCM WAV reader.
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
                    fs.Position += size + (size & 1); // chunks are word-aligned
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