using NAudio.Wave;

namespace Stt.Audio;

/// <summary>
/// Uncompressed PCM format description used by the capture pipeline.
/// </summary>
public sealed record PcmFormat
{
    public PcmFormat(int sampleRate, int channels, int bitsPerSample, bool isFloat)
    {
        if (sampleRate <= 0)
            throw new ArgumentOutOfRangeException(nameof(sampleRate));
        if (channels <= 0)
            throw new ArgumentOutOfRangeException(nameof(channels));
        if (isFloat)
        {
            if (bitsPerSample is not (32 or 64))
                throw new NotSupportedException($"Unsupported float PCM bit depth: {bitsPerSample}.");
        }
        else if (bitsPerSample is not (8 or 16 or 24 or 32))
        {
            throw new NotSupportedException($"Unsupported PCM bit depth: {bitsPerSample}.");
        }

        SampleRate = sampleRate;
        Channels = channels;
        BitsPerSample = bitsPerSample;
        IsFloat = isFloat;
    }

    public int SampleRate { get; }
    public int Channels { get; }
    public int BitsPerSample { get; }
    public bool IsFloat { get; }

    public int BytesPerSample => BitsPerSample / 8;

    public int FrameSize => BytesPerSample * Channels;

    public static PcmFormat FromWaveFormat(WaveFormat waveFormat)
    {
        var standard = waveFormat is WaveFormatExtensible extensible
            ? extensible.ToStandardWaveFormat()
            : waveFormat;

        var isFloat = standard.Encoding == WaveFormatEncoding.IeeeFloat;
        if (!isFloat && standard.Encoding != WaveFormatEncoding.Pcm)
            throw new NotSupportedException($"Unsupported capture wave format: {standard.Encoding}.");

        return new PcmFormat(standard.SampleRate, standard.Channels, standard.BitsPerSample, isFloat);
    }
}
