using System.Runtime.InteropServices;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Stt.Audio;

/// <summary>
/// In-memory capture buffer: converts raw capture bytes to mono float32 at the source rate,
/// then resamples to the backend's 16 kHz mono float32 constant on take. Never writes to disk.
/// </summary>
public sealed class AudioCaptureBuffer
{
    public const int BackendSampleRate = 16000;

    private readonly object _gate = new();
    private readonly PcmFormat _format;
    private readonly List<float> _monoSamples = new();
    private readonly byte[] _pendingFrame;
    private int _pendingCount;

    public AudioCaptureBuffer(PcmFormat format)
    {
        _format = format ?? throw new ArgumentNullException(nameof(format));
        _pendingFrame = new byte[format.FrameSize];
    }

    public PcmFormat Format => _format;

    public int BufferedSampleCount
    {
        get
        {
            lock (_gate)
                return _monoSamples.Count;
        }
    }

    public void Append(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length == 0)
            return;

        lock (_gate)
        {
            var frameSize = _format.FrameSize;

            if (_pendingCount > 0)
            {
                var needed = frameSize - _pendingCount;
                var take = Math.Min(needed, bytes.Length);
                bytes[..take].CopyTo(_pendingFrame.AsSpan(_pendingCount));
                _pendingCount += take;
                bytes = bytes[take..];
                if (_pendingCount == frameSize)
                {
                    AppendFrame(_pendingFrame);
                    _pendingCount = 0;
                }
            }

            while (bytes.Length >= frameSize)
            {
                AppendFrame(bytes[..frameSize]);
                bytes = bytes[frameSize..];
            }

            if (bytes.Length > 0)
            {
                bytes.CopyTo(_pendingFrame);
                _pendingCount = bytes.Length;
            }
        }
    }

    /// <summary>
    /// Returns the captured audio as 16 kHz mono float32, zeroes and clears the internal buffer.
    /// </summary>
    public float[] Take16kMono()
    {
        float[] source;
        lock (_gate)
        {
            if (_monoSamples.Count == 0)
            {
                _pendingCount = 0;
                return Array.Empty<float>();
            }

            source = _monoSamples.ToArray();
            ClearLocked();
        }

        if (_format.SampleRate == BackendSampleRate)
            return source;

        try
        {
            return Resample(source, _format.SampleRate, BackendSampleRate);
        }
        finally
        {
            Array.Clear(source);
        }
    }

    /// <summary>
    /// Discards all buffered audio without resampling. Used on failure and teardown paths.
    /// </summary>
    public void Discard()
    {
        lock (_gate)
            ClearLocked();
    }

    private void ClearLocked()
    {
        if (_monoSamples.Count > 0)
            CollectionsMarshal.AsSpan(_monoSamples).Clear();
        _monoSamples.Clear();
        _pendingCount = 0;
        if (_pendingFrame.Length > 0)
            _pendingFrame.AsSpan().Clear();
    }

    private void AppendFrame(ReadOnlySpan<byte> frame)
    {
        _monoSamples.Add(PcmSampleReader.ReadMonoFrame(frame, _format));
    }

    private static float[] Resample(float[] source, int sourceRate, int targetRate)
    {
        var provider = new MonoArraySampleProvider(source, sourceRate);
        var resampler = new WdlResamplingSampleProvider(provider, targetRate);
        var approximate = (int)Math.Min(int.MaxValue, (long)source.Length * targetRate / sourceRate + 64);
        var output = new List<float>(Math.Max(16, approximate));
        var chunk = new float[4096];
        while (true)
        {
            var read = resampler.Read(chunk, 0, chunk.Length);
            if (read <= 0)
                break;
            for (var i = 0; i < read; i++)
                output.Add(chunk[i]);
        }

        Array.Clear(chunk);
        return output.ToArray();
    }

    private sealed class MonoArraySampleProvider : ISampleProvider
    {
        private readonly float[] _samples;
        private int _position;

        public MonoArraySampleProvider(float[] samples, int sampleRate)
        {
            _samples = samples;
            WaveFormat = WaveFormat.CreateIeeeFloatWaveFormat(sampleRate, 1);
        }

        public WaveFormat WaveFormat { get; }

        public int Read(float[] buffer, int offset, int count)
        {
            var available = _samples.Length - _position;
            if (available <= 0)
                return 0;

            var toCopy = Math.Min(available, count);
            Array.Copy(_samples, _position, buffer, offset, toCopy);
            _position += toCopy;
            return toCopy;
        }
    }
}
