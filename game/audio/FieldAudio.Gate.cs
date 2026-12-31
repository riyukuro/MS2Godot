using System;
using Godot;
using Ms2.Audio;

namespace Ms2Godot;

/// <summary>
/// The perf gate's 3D voices (a gate session only). The engine keeps a playback object for each sound it plays, and lets go
/// of it when the audio thread has mixed the sound to its end. That thread runs on wall time, the gate's frames do not, so
/// the objects of every window with a step or a hit in it moved by the sounds that happened to end in it (-10 to 33). In a
/// gate session a 3D sound runs through all of the client's own work (its event, its voice, its decode, its rolloff), but
/// the engine does not play it: a one-shot ends after its length by the game's clock.
/// </summary>
public partial class FieldAudio
{
    /// <summary>When each voice's one-shot ends (<see cref="loopClock"/>; infinity: none). Null outside a gate session.</summary>
    double[] gateEnds3d;

    /// <summary>From here on the engine plays no 3D sound. The ones it plays now stop, so none ends in a window.</summary>
    public void GateHold3d()
    {
        gateEnds3d = new double[EffectVoiceSlots.ClientChannels];
        Array.Fill(gateEnds3d, double.PositiveInfinity);
        for (int i = 0; i < voices3d.Length; i++)
        {
            if (voices3d[i] is not { } v || !IsInstanceValid(v) || !v.Playing) continue;
            bool loops = waves3d[i]?.Loops == true;     // whatever the stream is, a decoded wave or the bank's own bytes
            v.Stop();
            if (!loops) gateEnds3d[i] = loopClock;
        }
    }

    /// <summary>A voice's sound in a gate session: nothing is played, and a one-shot's end is noted.</summary>
    void GateStart3d(AudioStreamPlayer3D v, int slot, SoundClip clip) =>
        gateEnds3d[slot] = clip.Loops ? double.PositiveInfinity : loopClock + v.Stream.GetLength() / v.PitchScale;

    /// <summary>Each frame of a gate session: the one-shots whose length has passed are played out, as the engine's
    /// Finished does it for a player.</summary>
    void GateEnd3d()
    {
        for (int i = 0; i < gateEnds3d.Length; i++)
        {
            if (gateEnds3d[i] > loopClock) continue;
            gateEnds3d[i] = double.PositiveInfinity;
            Played(i);
        }
    }
}
