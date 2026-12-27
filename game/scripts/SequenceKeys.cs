using System;
using Godot;

namespace Ms2Godot;

/// <summary>
/// The text keys of the sequences one body plays, each with the name of the sequence it belongs to, and the end of the one played
/// last. The engine throws the keys (<see cref="KeyTrack"/>); this tells which play they are of: a play call takes effect at once
/// here, while keys of the play before it may still wait. In the original they are told before the call, as every callback of a frame
/// is, and a state that takes only its target's keys knows them by the sequence id.
/// </summary>
public sealed class SequenceKeys : IDisposable
{
    /// <summary>The key a sequence ends with (EndOfSequence).</summary>
    public const string EndText = "end";

    KeyTrack track;
    AnimationPlayer player;
    string current, before, earlierName, faded;
    int earlier, at;      // the first key of the current play in the list; the key being told
    bool taking;

    /// <summary>The sequence played last has thrown its "end" key (EndOfSequence). Every play call clears it.</summary>
    public bool Ended { get; private set; }

    /// <summary><see cref="Ended"/> came true, or came again on a loop's next pass, in the step whose keys were taken last.</summary>
    public bool EndedNow { get; private set; }

    /// <summary>The last "end" key's time in the clip, and the seconds between it and the end of the step that passed it.</summary>
    public double EndTime { get; private set; }
    public double EndAgo { get; private set; }

    /// <summary>A new step of the state: what ended in the one before is told.</summary>
    public void NewStep() => EndedNow = false;

    /// <summary>The engine's side, null before the first <see cref="Begun"/>.</summary>
    internal KeyTrack Track => track;

    /// <summary>The keys are being handed on right now.</summary>
    internal bool Taking => taking;

    /// <summary>Some keys wait (no engine call).</summary>
    public bool Any => track != null && track.Any;

    /// <summary>
    /// <paramref name="name"/> was played on <paramref name="anim"/>, after its Play and Seek calls. <paramref name="goesOn"/>: it was
    /// playing and plays on, so its keys go on too; one that has ended and stands at its end stays ended.
    /// </summary>
    public void Begun(AnimationPlayer anim, string name, bool goesOn = false)
    {
        if (track == null) track = new KeyTrack(anim);
        else if (!ReferenceEquals(player, anim)) track.Follow(anim);
        player = anim;
        if (!goesOn)
        {
            if (!taking) { if (earlier == 0 || track.Waiting == 0) earlierName = current; earlier = track.Waiting; }
            else { if (at >= earlier) earlierName = current; earlier = int.MaxValue; }
            track.Restart();
        }
        if (!goesOn || current != name || anim.IsPlaying()) Ended = false;
        EndedNow = false;
        if (current != name) { before = current; current = name; }
    }

    /// <summary>The current sequence was taken back to its start by a seek of its state: its keys come again from 0.</summary>
    public void Restarted() { if (track != null) Begun(player, current); }

    /// <summary>The keys thrown since the last call, in the order of their times; <see cref="Taken"/> closes the walk.</summary>
    public ReadOnlySpan<KeyEvent> Take()
    {
        var keys = track.Take();
        taking = true;
        faded = before;
        at = 0;
        return keys;
    }

    /// <summary>The sequence key <paramref name="i"/> of the walk belongs to: the current one's, the one's played before it, or the one
    /// that fades out.</summary>
    public string Of(int i, in KeyEvent key)
    {
        at = i;
        return !key.Target ? faded : i < earlier ? earlierName : current;
    }

    /// <summary>Key <paramref name="i"/> was handed on: the "end" of the sequence played last ends it. One of a play that a handler or
    /// a call has replaced does not end the new one.</summary>
    public void Told(int i, in KeyEvent key)
    {
        if (!key.Target || i < earlier || key.Text != EndText) return;
        Ended = EndedNow = true;
        EndTime = key.Time;
        EndAgo = key.Ago;
    }

    /// <summary>The walk is over.</summary>
    public void Taken() { taking = false; earlier = 0; }

    public void Dispose()
    {
        track?.Dispose();
        track = null;
        player = null;
        earlier = 0;   // the keys that waited are gone with it
        taking = false;
    }
}

/// <summary>Seeks on a body whose animation may be paused.</summary>
public static class SequenceSeek
{
    /// <summary>The playing sequence stands at <paramref name="seconds"/> at once, its pose too. An AnimationPlayer that is not active
    /// (a paused body) takes no seek, so it is active for this call.</summary>
    public static void SeekNow(this AnimationPlayer p, double seconds)
    {
        bool runs = p.Active;
        if (!runs) p.Active = true;
        p.Seek(seconds, true);
        if (!runs) p.Active = false;
    }
}
