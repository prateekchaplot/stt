using System.Buffers.Binary;
using Stt.Audio;

namespace Stt.Tests;

public sealed class AudioCaptureBufferTests
{
    private static byte[] Float32Bytes(params float[] samples)
    {
        var bytes = new byte[samples.Length * sizeof(float)];
        for (var i = 0; i < samples.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan(i * sizeof(float)), samples[i]);
        return bytes;
    }

    [Fact]
    public void Stereo_float32_downmix_averages_channels_to_mono()
    {
        var buffer = new AudioCaptureBuffer(new PcmFormat(16000, 2, 32, isFloat: true));
        // frames: (1,0), (0.25,0.75), (-1,1)
        var bytes = Float32Bytes(1f, 0f, 0.25f, 0.75f, -1f, 1f);

        buffer.Append(bytes);

        var mono = buffer.Take16kMono();
        Assert.Equal(new[] { 0.5f, 0.5f, 0f }, mono);
    }

    [Fact]
    public void Chunk_split_across_frame_boundary_is_reassembled()
    {
        var buffer = new AudioCaptureBuffer(new PcmFormat(16000, 2, 32, isFloat: true));
        var bytes = Float32Bytes(1f, 0f, 0.25f, 0.75f);

        buffer.Append(bytes.AsSpan(0, 3));
        buffer.Append(bytes.AsSpan(3));

        var mono = buffer.Take16kMono();
        Assert.Equal(new[] { 0.5f, 0.5f }, mono);
    }

    [Fact]
    public void Sixteen_bit_pcm_is_converted_to_normalized_float_and_downmixed()
    {
        var buffer = new AudioCaptureBuffer(new PcmFormat(16000, 2, 16, isFloat: false));
        short[] interleaved = [32767, 0, -32768, -32768];
        var bytes = new byte[interleaved.Length * 2];
        for (var i = 0; i < interleaved.Length; i++)
            BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(i * 2), interleaved[i]);

        buffer.Append(bytes);

        var mono = buffer.Take16kMono();
        Assert.Equal(2, mono.Length);
        Assert.InRange(mono[0], 0.499f, 0.501f);
        Assert.Equal(-1f, mono[1], 3);
    }

    [Fact]
    public void Twenty_four_bit_pcm_sign_extends_correctly()
    {
        var buffer = new AudioCaptureBuffer(new PcmFormat(16000, 1, 24, isFloat: false));
        // 0.5 = 0x400000 -> 00 00 40; -0.5 = 0xC00000 -> 00 00 C0
        byte[] bytes = [0x00, 0x00, 0x40, 0x00, 0x00, 0xC0];

        buffer.Append(bytes);

        var mono = buffer.Take16kMono();
        Assert.Equal(2, mono.Length);
        Assert.InRange(mono[0], 0.499f, 0.501f);
        Assert.InRange(mono[1], -0.501f, -0.499f);
    }

    [Fact]
    public void Forty_eight_khz_stereo_resamples_to_sixteen_khz_mono_and_preserves_tone()
    {
        const int sourceRate = 48000;
        const int channels = 2;
        const int frameCount = sourceRate; // exactly 1 second
        const float amplitude = 0.5f;
        const double frequency = 1000.0;
        var buffer = new AudioCaptureBuffer(new PcmFormat(sourceRate, channels, 32, isFloat: true));

        for (var offset = 0; offset < frameCount; offset += 1024)
        {
            var count = Math.Min(1024, frameCount - offset);
            var bytes = new byte[count * channels * sizeof(float)];
            for (var i = 0; i < count; i++)
            {
                var sample = (float)(amplitude * Math.Sin(2 * Math.PI * frequency * (offset + i) / sourceRate));
                for (var c = 0; c < channels; c++)
                    BinaryPrimitives.WriteSingleLittleEndian(bytes.AsSpan((i * channels + c) * sizeof(float)), sample);
            }

            buffer.Append(bytes);
        }

        var mono = buffer.Take16kMono();

        Assert.InRange(mono.Length, 15950, 16000);
        // Independent check: correlate with 1 kHz sin/cos at 16 kHz; magnitude should be ~amplitude.
        double sinSum = 0, cosSum = 0;
        for (var i = 0; i < mono.Length; i++)
        {
            var phase = 2 * Math.PI * frequency * i / 16000.0;
            sinSum += mono[i] * Math.Sin(phase);
            cosSum += mono[i] * Math.Cos(phase);
        }

        var magnitude = 2.0 * Math.Sqrt(sinSum * sinSum + cosSum * cosSum) / mono.Length;
        Assert.InRange(magnitude, amplitude * 0.9, amplitude * 1.1);
    }

    [Fact]
    public void Take_clears_internal_audio_and_discard_clears_without_resampling()
    {
        var buffer = new AudioCaptureBuffer(new PcmFormat(16000, 1, 32, isFloat: true));
        buffer.Append(Float32Bytes(0.5f));
        Assert.Equal(1, buffer.BufferedSampleCount);

        var first = buffer.Take16kMono();
        Assert.Single(first);
        Assert.Equal(0, buffer.BufferedSampleCount);
        Assert.Empty(buffer.Take16kMono());

        buffer.Append(Float32Bytes(0.25f, 0.75f));
        buffer.Discard();
        Assert.Equal(0, buffer.BufferedSampleCount);
        Assert.Empty(buffer.Take16kMono());
    }
}
