using System.Buffers.Binary;

namespace Stt.Audio;

/// <summary>
/// Decodes one interleaved PCM frame into a normalized mono float sample.
/// Shared by the capture buffer and the live Silence Rule measurement.
/// </summary>
internal static class PcmSampleReader
{
    public static float ReadMonoFrame(ReadOnlySpan<byte> frame, PcmFormat format)
    {
        float sum = 0;
        var offset = 0;
        var bytesPerSample = format.BytesPerSample;
        for (var channel = 0; channel < format.Channels; channel++)
        {
            sum += ReadSample(frame.Slice(offset, bytesPerSample), format);
            offset += bytesPerSample;
        }

        return sum / format.Channels;
    }

    private static float ReadSample(ReadOnlySpan<byte> sample, PcmFormat format)
    {
        if (format.IsFloat)
        {
            return format.BitsPerSample switch
            {
                32 => BinaryPrimitives.ReadSingleLittleEndian(sample),
                64 => (float)BinaryPrimitives.ReadDoubleLittleEndian(sample),
                _ => throw new NotSupportedException(),
            };
        }

        return format.BitsPerSample switch
        {
            8 => (sample[0] - 128) / 128f,
            16 => BinaryPrimitives.ReadInt16LittleEndian(sample) / 32768f,
            24 => ReadInt24(sample) / 8388608f,
            32 => BinaryPrimitives.ReadInt32LittleEndian(sample) / 2147483648f,
            _ => throw new NotSupportedException(),
        };
    }

    private static int ReadInt24(ReadOnlySpan<byte> sample)
    {
        var value = sample[0] | (sample[1] << 8) | (sample[2] << 16);
        if ((value & 0x800000) != 0)
            value |= unchecked((int)0xFF000000);
        return value;
    }
}
