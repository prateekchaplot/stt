using System.Media;
using Stt.Sessions;

namespace Stt.Audio;

/// <summary>
/// Windows system sound cues: two rising beeps on start, one beep on stop.
/// The start cue pairs two distinct system sounds with a short gap.
/// </summary>
public sealed class SystemSoundCues : ISoundCues
{
    private static readonly TimeSpan RisingGap = TimeSpan.FromMilliseconds(150);

    public void PlayStart()
    {
        try
        {
            SystemSounds.Beep.Play();
            _ = Task.Delay(RisingGap).ContinueWith(_ =>
            {
                try
                {
                    SystemSounds.Asterisk.Play();
                }
                catch
                {
                }
            });
        }
        catch
        {
        }
    }

    public void PlayStop()
    {
        try
        {
            SystemSounds.Beep.Play();
        }
        catch
        {
        }
    }
}
