using Whisper.net;

namespace Stt.Backend;

/// <summary>
/// Normalizes silero VAD segments into 16 kHz mono float32 speech audio: converts segment
/// times to sample ranges (floor start, ceil end), clamps to the buffer, sorts by start,
/// merges overlapping or adjacent ranges, and concatenates the remaining spans.
/// Shared by the product backend and the validation harness.
/// </summary>
public static class VadSpeechTrimmer
{
    public const float DefaultSampleRate = 16000f;

    public static float[] ExtractSpeech(
        ReadOnlySpan<float> samples,
        IReadOnlyList<VadSegmentData> segments,
        float sampleRate = DefaultSampleRate)
    {
        ArgumentNullException.ThrowIfNull(segments);
        if (sampleRate <= 0 || !float.IsFinite(sampleRate))
            throw new ArgumentOutOfRangeException(nameof(sampleRate), "Sample rate must be positive and finite.");

        var ranges = new List<(int Start, int End)>(segments.Count);
        foreach (var segment in segments)
        {
            var start = (int)Math.Floor(segment.Start.TotalSeconds * sampleRate);
            var end = (int)Math.Ceiling(segment.End.TotalSeconds * sampleRate);
            start = Math.Clamp(start, 0, samples.Length);
            end = Math.Clamp(end, 0, samples.Length);
            if (end > start)
                ranges.Add((start, end));
        }

        if (ranges.Count == 0)
            return Array.Empty<float>();

        ranges.Sort((a, b) => a.Start.CompareTo(b.Start));
        var merged = new List<(int Start, int End)>(ranges.Count);
        foreach (var range in ranges)
        {
            if (merged.Count > 0 && range.Start <= merged[^1].End)
            {
                var last = merged[^1];
                merged[^1] = (last.Start, Math.Max(last.End, range.End));
            }
            else
            {
                merged.Add(range);
            }
        }

        var total = 0;
        foreach (var (start, end) in merged)
            total += end - start;
        if (total == 0)
            return Array.Empty<float>();

        var output = new float[total];
        var offset = 0;
        foreach (var (start, end) in merged)
        {
            var length = end - start;
            samples.Slice(start, length).CopyTo(output.AsSpan(offset, length));
            offset += length;
        }

        return output;
    }
}
