using Stt.Audio;

namespace Stt.Tests;

public sealed class SystemSoundCuesTests
{
    [Fact]
    public async Task Start_cue_plays_two_ascending_beeps_with_gap()
    {
        var beeps = new List<(uint FrequencyHz, uint DurationMs)>();
        var secondBeep = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        TimeSpan? gap = null;
        var cues = new SystemSoundCues(
            (frequency, duration) =>
            {
                lock (beeps)
                {
                    beeps.Add((frequency, duration));
                    if (beeps.Count == 2)
                        secondBeep.TrySetResult();
                }

                return true;
            },
            delay =>
            {
                gap = delay;
                return Task.CompletedTask;
            },
            () => { });

        cues.PlayStart();
        await secondBeep.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(2, beeps.Count);
        Assert.True(beeps[0].FrequencyHz > 0);
        Assert.True(beeps[1].FrequencyHz > beeps[0].FrequencyHz, "start cue must rise in pitch");
        Assert.Equal(SystemSoundCues.StartBeepDurationMs, beeps[0].DurationMs);
        Assert.Equal(SystemSoundCues.StartBeepDurationMs, beeps[1].DurationMs);
        Assert.NotNull(gap);
        Assert.True(gap > TimeSpan.Zero);
    }

    [Fact]
    public void Stop_cue_plays_one_beep()
    {
        var stopCount = 0;
        var cues = new SystemSoundCues(
            (_, _) => true,
            _ => Task.CompletedTask,
            () => stopCount++);

        cues.PlayStop();

        Assert.Equal(1, stopCount);
    }
}
