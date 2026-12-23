using Stt.Audio;
using Stt.Config;

namespace Stt.Sessions;

/// <summary>
/// Live Silence Rule: measures RMS energy on the normalized mono capture stream in short
/// analysis windows, records whether speech was ever detected, and reports when sustained
/// silence reaches the configured timeout. Timeout 0 disables auto-stop but speech detection
/// still runs for the no-speech skip.
/// </summary>
public sealed class SilenceRule
{
    private const int AnalysisWindowsPerSecond = 50;

    private readonly PcmFormat _format;
    private readonly double _threshold;
    private readonly double _timeoutSeconds;
    private readonly int _windowSamples;
    private readonly byte[] _pendingFrame;
    private int _pendingCount;
    private double _windowSumSquares;
    private int _windowSampleCount;
    private long _silenceSamples;
    private bool _autoStopped;

    public SilenceRule(SilenceConfig config, PcmFormat format)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(format);
        _format = format;
        _threshold = config.RmsThreshold;
        _timeoutSeconds = config.TimeoutSeconds;
        _windowSamples = Math.Max(1, format.SampleRate / AnalysisWindowsPerSecond);
        _pendingFrame = new byte[format.FrameSize];
    }

    public bool SpeechDetected { get; private set; }

    public double SilenceSeconds => (double)_silenceSamples / _format.SampleRate;

    /// <summary>
    /// Processes a raw capture chunk. Returns true on the transition that crosses the configured
    /// silence timeout; false otherwise (including when auto-stop is disabled or already fired).
    /// </summary>
    public bool Process(ReadOnlySpan<byte> bytes)
    {
        if (bytes.IsEmpty)
            return false;

        var triggered = false;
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
                triggered |= ProcessFrame(_pendingFrame);
                _pendingCount = 0;
            }
        }

        while (bytes.Length >= frameSize)
        {
            triggered |= ProcessFrame(bytes[..frameSize]);
            bytes = bytes[frameSize..];
        }

        if (bytes.Length > 0)
        {
            bytes.CopyTo(_pendingFrame);
            _pendingCount = bytes.Length;
        }

        // Flush the partial analysis window at the chunk boundary so silence duration is counted
        // exactly per sample and auto-stop does not wait for a follow-up capture chunk.
        triggered |= EvaluateWindow();
        return triggered;
    }

    /// <summary>
    /// Accounts for any remaining partial window when the session ends, so a short trailing
    /// speech burst still counts as detected speech.
    /// </summary>
    public void Finish()
    {
        EvaluateWindow();
        _pendingCount = 0;
        Array.Clear(_pendingFrame);
    }

    private bool ProcessFrame(ReadOnlySpan<byte> frame)
    {
        var sample = PcmSampleReader.ReadMonoFrame(frame, _format);
        _windowSumSquares += (double)sample * sample;
        _windowSampleCount++;
        if (_windowSampleCount < _windowSamples)
            return false;
        return EvaluateWindow();
    }

    private bool EvaluateWindow()
    {
        if (_windowSampleCount == 0)
            return false;

        var count = _windowSampleCount;
        var rms = Math.Sqrt(_windowSumSquares / count);
        _windowSumSquares = 0;
        _windowSampleCount = 0;

        if (rms >= _threshold)
        {
            SpeechDetected = true;
            _silenceSamples = 0;
            return false;
        }

        if (_timeoutSeconds <= 0 || _autoStopped)
            return false;

        _silenceSamples += count;
        if ((double)_silenceSamples / _format.SampleRate < _timeoutSeconds)
            return false;

        _autoStopped = true;
        return true;
    }
}
