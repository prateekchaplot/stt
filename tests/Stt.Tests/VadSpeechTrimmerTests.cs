using Stt.Backend;
using Whisper.net;

namespace Stt.Tests;

public sealed class VadSpeechTrimmerTests
{
    private static float[] Samples(int count) =>
        Enumerable.Range(0, count).Select(i => (float)i).ToArray();

    private static VadSegmentData Segment(double startSeconds, double endSeconds) =>
        new(TimeSpan.FromSeconds(startSeconds), TimeSpan.FromSeconds(endSeconds));

    [Fact]
    public void Overlapping_adjacent_and_unsorted_segments_are_sorted_merged_and_spliced()
    {
        var samples = Samples(10);

        var speech = VadSpeechTrimmer.ExtractSpeech(
            samples,
            new[]
            {
                Segment(0.7, 0.9),
                Segment(0.3, 0.7),
                Segment(0.1, 0.15),
                Segment(0.2, 0.5),
            },
            sampleRate: 10f);

        // Ranges: [1,2), [2,5), [3,7), [7,9) -> merged [1,9) -> samples 1..8.
        Assert.Equal(new[] { 1f, 2f, 3f, 4f, 5f, 6f, 7f, 8f }, speech);
    }

    [Fact]
    public void Disjoint_segments_concatenate_in_time_order_without_duplicates()
    {
        var samples = Samples(10);

        var speech = VadSpeechTrimmer.ExtractSpeech(
            samples,
            new[] { Segment(0.6, 0.8), Segment(0.1, 0.3) },
            sampleRate: 10f);

        Assert.Equal(new[] { 1f, 2f, 6f, 7f }, speech);
    }

    [Fact]
    public void Out_of_bounds_and_empty_segments_are_clamped_or_skipped()
    {
        var samples = Samples(5);

        var speech = VadSpeechTrimmer.ExtractSpeech(
            samples,
            new[] { Segment(-1, 2), Segment(2, 1), Segment(0.4, 9) },
            sampleRate: 10f);

        Assert.Equal(new[] { 0f, 1f, 2f, 3f, 4f }, speech);
    }

    [Fact]
    public void No_valid_segments_returns_empty()
    {
        Assert.Empty(VadSpeechTrimmer.ExtractSpeech(
            Samples(5),
            new[] { Segment(0.5, 0.5) },
            sampleRate: 10f));
    }
}
