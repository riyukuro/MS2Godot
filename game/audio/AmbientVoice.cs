using Godot;
using Ms2.Audio;

namespace Ms2Godot;

/// <summary>
/// An ambient sound's player: a loop decoded whole plays its stream (<see cref="PlayWav"/>), a long one from its compressed
/// frames as it plays (<see cref="PlayLoop"/>, <see cref="StreamFeed"/>). <see cref="PlayFrom"/> and <see cref="StopVoice"/>
/// cover both.
/// </summary>
public partial class AmbientVoice : AudioStreamPlayer3D
{
    readonly StreamFeed feed = new(static _ => { });
    MpegStream loop;
    int loopFade;

    public void PlayWav(AudioStreamWav wav)
    {
        feed.Stop();
        loop = null;
        Stream = wav;
        Play();
    }

    /// <summary>Plays <paramref name="source"/> as a loop with a fade-in of <paramref name="fadeFrames"/> (its baked
    /// stream's frames, <see cref="MpegStreamCursor"/>) from <paramref name="from"/> seconds.</summary>
    public void PlayLoop(MpegStream source, int fadeFrames, double from = 0)
    {
        (loop, loopFade) = (source, fadeFrames);
        Stream = StreamFeed.Generator(source.Rate);
        feed.Start(() => Play(), GetStreamPlayback, source, fadeFrames, true, (long)System.Math.Round(from * source.Rate));
    }

    /// <summary>Sets <paramref name="source"/> as the voice's loop without playing it (<see cref="PlayFrom"/> starts it).</summary>
    public void HoldLoop(MpegStream source, int fadeFrames)
    {
        feed.Stop();
        (loop, loopFade) = (source, fadeFrames);
        Stream = StreamFeed.Generator(source.Rate);
    }

    /// <summary>Plays the voice's loop again from <paramref name="seconds"/>.</summary>
    public void PlayFrom(double seconds)
    {
        if (loop != null) PlayLoop(loop, loopFade, seconds);
        else Play((float)seconds);
    }

    public void StopVoice()
    {
        feed.Stop();
        Stop();
    }

    public override void _Notification(int what)
    {
        if (what == NotificationPredelete) feed.Stop();
    }
}
