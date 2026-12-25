using System.Buffers.Binary;
using Stt.Audio;
using Stt.Config;
using Stt.Sessions;

namespace Stt.Tests;

public sealed class SilenceRuleTests
{
    private static readonly PcmFormat Float16kMono = new(16000, 1, 32, isFloat: true);

    private static byte[] FloatBytes(params float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), samples[i]);
        return bytes;
    }

    private static byte[] Constant(int sampleCount, float value)
    {
        var samples = new float[sampleCount];
        Array.Fill(samples, value);
        return FloatBytes(samples);
    }

    private static byte[] Sine(int sampleRate, int sampleCount, double amplitude, double frequency)
    {
        var samples = new float[sampleCount];
        for (var i = 0; i < sampleCount; i++)
            samples[i] = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * i / sampleRate));
        return FloatBytes(samples);
    }

    [Fact]
    public void Default_three_seconds_of_silence_triggers_auto_stop_without_speech()
    {
        var rule = new SilenceRule(new SilenceConfig(), Float16kMono);

        var triggeredEarly = rule.Process(Constant(16000 * 29 / 10, 0f));
        Assert.False(triggeredEarly);
        Assert.False(rule.SpeechDetected);

        var triggered = rule.Process(Constant(1600, 0f));
        Assert.True(triggered);
        Assert.False(rule.SpeechDetected);
    }

    [Fact]
    public void Quiet_speech_above_threshold_is_detected_and_resets_trailing_silence()
    {
        var rule = new SilenceRule(new SilenceConfig(), Float16kMono);

        Assert.False(rule.Process(Constant(16000, 0f)));
        // 0.02 amplitude sine: RMS ~0.014 > 0.01 default threshold.
        Assert.False(rule.Process(Sine(16000, 1600, 0.02, 1000)));
        Assert.True(rule.SpeechDetected);

        var triggeredEarly = rule.Process(Constant(16000 * 29 / 10, 0f));
        Assert.False(triggeredEarly);

        var triggered = rule.Process(Constant(1600, 0f));
        Assert.True(triggered);
        Assert.True(rule.SpeechDetected);
    }

    [Fact]
    public void Signal_below_rms_threshold_counts_as_silence()
    {
        var rule = new SilenceRule(new SilenceConfig(), Float16kMono);

        // 0.005 amplitude sine: RMS ~0.0035 < 0.01.
        var triggered = rule.Process(Sine(16000, 16000 * 3, 0.005, 1000));

        Assert.True(triggered);
        Assert.False(rule.SpeechDetected);
    }

    [Fact]
    public void Zero_silence_period_disables_auto_stop_but_still_tracks_speech()
    {
        var rule = new SilenceRule(new SilenceConfig { TimeoutSeconds = 0 }, Float16kMono);

        Assert.False(rule.Process(Constant(16000 * 10, 0f)));
        Assert.False(rule.SpeechDetected);

        Assert.False(rule.Process(Constant(8000, 0.5f)));
        Assert.True(rule.SpeechDetected);

        Assert.False(rule.Process(Constant(16000 * 10, 0f)));
    }

    [Fact]
    public void Sixteen_bit_pcm_samples_are_normalized_before_rms_thresholding()
    {
        var format = new PcmFormat(16000, 1, 16, isFloat: false);

        static byte[] Int16Bytes(int sampleCount, short value)
        {
            var bytes = new byte[sampleCount * sizeof(short)];
            for (var i = 0; i < sampleCount; i++)
                BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * sizeof(short)), value);
            return bytes;
        }

        // 200 / 32768 ~= 0.0061 < 0.01: counts as silence and auto-stops.
        var silentRule = new SilenceRule(new SilenceConfig(), format);
        Assert.True(silentRule.Process(Int16Bytes(48000, 200)));
        Assert.False(silentRule.SpeechDetected);

        // 500 / 32768 ~= 0.0153 > 0.01: detected as speech.
        var speechRule = new SilenceRule(new SilenceConfig(), format);
        Assert.False(speechRule.Process(Int16Bytes(1600, 500)));
        Assert.True(speechRule.SpeechDetected);
    }

    [Fact]
    public void Short_speech_burst_smaller_than_one_window_is_detected_at_chunk_boundary()
    {
        var rule = new SilenceRule(new SilenceConfig(), Float16kMono);

        rule.Process(Constant(100, 0.5f));
        Assert.True(rule.SpeechDetected);

        rule.Finish();
        Assert.True(rule.SpeechDetected);
    }

    [Fact]
    public void Stereo_48k_chunk_split_and_downmix_measure_silence_on_normalized_stream()
    {
        const int rate = 48000;
        const int channels = 2;
        var format = new PcmFormat(rate, channels, 32, isFloat: true);
        var rule = new SilenceRule(new SilenceConfig(), format);

        byte[] Stereo(byte[] monoBytes, int frames)
        {
            var bytes = new byte[frames * channels * sizeof(float)];
            for (var i = 0; i < frames; i++)
            {
                var sample = BinaryPrimitives.ReadSingleLittleEndian(monoBytes.AsSpan(i * sizeof(float)));
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((i * channels) * sizeof(float)), sample);
                BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((i * channels + 1) * sizeof(float)), sample);
            }

            return bytes;
        }

        void FeedChunked(byte[] bytes)
        {
            const int chunk = 4001; // not a multiple of frame size, exercises partial frames
            for (var offset = 0; offset < bytes.Length; offset += chunk)
                rule.Process(bytes.AsSpan(offset, Math.Min(chunk, bytes.Length - offset)));
        }

        // 0.1 s quiet speech at 48 kHz stereo.
        FeedChunked(Stereo(Sine(rate, rate / 10, 0.02, 1000), rate / 10));
        Assert.True(rule.SpeechDetected);

        // 2.9 s trailing silence: not yet.
        var silence = new byte[rate * channels * sizeof(float) * 29 / 10];
        FeedChunked(silence);

        // 0.1 s more: hits the 3 s threshold (4800 stereo frames).
        var tailBytes = new byte[4800 * channels * sizeof(float)];
        var triggered = false;
        const int tailChunk = 4001;
        for (var offset = 0; offset < tailBytes.Length; offset += tailChunk)
        {
            if (rule.Process(tailBytes.AsSpan(offset, Math.Min(tailChunk, tailBytes.Length - offset))))
                triggered = true;
        }

        Assert.True(rule.SpeechDetected);
        Assert.True(triggered);
    }
}
