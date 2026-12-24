using System.Media;
using System.Runtime.InteropServices;
using Stt.Sessions;

namespace Stt.Audio;

/// <summary>
/// Windows sound cues: two rising beeps on start, one beep on stop.
/// The start cue uses the Win32 Beep API with ascending frequencies on a background task.
/// </summary>
public sealed class SystemSoundCues : ISoundCues
{
    public const uint StartLowFrequencyHz = 900;
    public const uint StartHighFrequencyHz = 1400;
    public const uint StartBeepDurationMs = 120;
    public static readonly TimeSpan RisingGap = TimeSpan.FromMilliseconds(150);

    private readonly Func<uint, uint, bool> _beep;
    private readonly Func<TimeSpan, Task> _delay;
    private readonly Action _stopCue;

    public SystemSoundCues()
        : this(NativeBeep, Task.Delay, () => SystemSounds.Beep.Play())
    {
    }

    internal SystemSoundCues(
        Func<uint, uint, bool> beep,
        Func<TimeSpan, Task> delay,
        Action stopCue)
    {
        _beep = beep ?? throw new ArgumentNullException(nameof(beep));
        _delay = delay ?? throw new ArgumentNullException(nameof(delay));
        _stopCue = stopCue ?? throw new ArgumentNullException(nameof(stopCue));
    }

    public void PlayStart()
    {
        _ = Task.Run(async () =>
        {
            try
            {
                _beep(StartLowFrequencyHz, StartBeepDurationMs);
                await _delay(RisingGap).ConfigureAwait(false);
                _beep(StartHighFrequencyHz, StartBeepDurationMs);
            }
            catch
            {
            }
        });
    }

    public void PlayStop()
    {
        try
        {
            _stopCue();
        }
        catch
        {
        }
    }

    private static bool NativeBeep(uint frequencyHz, uint durationMs)
    {
        try
        {
            return Beep(frequencyHz, durationMs);
        }
        catch
        {
            return false;
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Beep(uint dwFreq, uint dwDuration);
}
