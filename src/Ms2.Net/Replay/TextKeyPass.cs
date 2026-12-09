using System.Collections.Generic;

namespace Ms2.Net.Replay;

/// <summary>Where one text key of a sequence goes: the owner's TextKeyEvent. <see cref="Key"/> returns false to stop the
/// pass (a key that took the sequence back, so its later keys are thrown from the new start).</summary>
public interface ITextKeySink
{
    bool Key(double time, string text);
}

/// <summary>
/// The one text-key crossing rule. NiActorManager throws the keys of a sequence between its last update and this one to the
/// owner's TextKeyEvent (PCBase::TextKeyEvent, pcbase.cpp:997-1041; StateSkill::TextKeyEvent, stateskill.cpp:844-1030; the
/// npc's through the same state): a key after the last read time and not after the new one, so a key exactly on the new
/// time is thrown now and a key exactly on the last read time was thrown then. An activated sequence throws its keys from 0
/// at its first update (NiControllerSequence::ThrowAllTextKeys, m_bNeedFirstTextKey): <see cref="FromStart"/>.
/// A looping sequence whose time went backwards wrapped: the keys after the last time (the tail), then the keys up to the new
/// one (the head), as NiControllerSequence::ThrowAllTextKeys throws them (NiControllerSequence.cpp:546-575).
/// </summary>
public static class TextKeyPass
{
    /// <summary>The read mark of a sequence that has thrown nothing: every key from time 0 is still to come.</summary>
    public const double FromStart = double.NegativeInfinity;

    /// <summary>Whether a key at <paramref name="t"/> is thrown for a pass from <paramref name="from"/> to <paramref name="to"/>.
    /// A backwards pass throws nothing unless the sequence loops (<paramref name="wrap"/>).</summary>
    public static bool Crossed(double from, double to, double t, bool wrap) =>
        to >= from ? from < t && t <= to : wrap && (t > from || t <= to);

    /// <summary>Hands the keys of <paramref name="keys"/> that a pass from <paramref name="from"/> to <paramref name="to"/>
    /// crosses to <paramref name="sink"/> in the list's order, a wrap's tail before its head; false when the sink stopped the
    /// pass. No allocation.</summary>
    public static bool Walk<TSink>(IReadOnlyList<(double time, string text)> keys, double from, double to, bool wrap, ref TSink sink)
        where TSink : struct, ITextKeySink
    {
        if (keys == null) return true;
        if (wrap && to < from)
        {
            for (int i = 0; i < keys.Count; i++)
            {
                var (t, text) = keys[i];
                if (t > from && !sink.Key(t, text)) return false;
            }
            for (int i = 0; i < keys.Count; i++)
            {
                var (t, text) = keys[i];
                if (t <= to && !sink.Key(t, text)) return false;
            }
            return true;
        }
        for (int i = 0; i < keys.Count; i++)
        {
            var (t, text) = keys[i];
            if (Crossed(from, to, t, wrap) && !sink.Key(t, text)) return false;
        }
        return true;
    }
}

/// <summary>One actor's read mark on the sequence it plays, and the pass over it (<see cref="TextKeyPass"/>).</summary>
public sealed class TextKeyReader
{
    /// <summary>The sequence time the keys were read up to; <see cref="TextKeyPass.FromStart"/> for a sequence not read yet.</summary>
    public double Mark { get; set; } = TextKeyPass.FromStart;

    /// <summary>The sequence was activated again or taken back to another time (Play, Seek): the next pass throws its keys from 0
    /// up to the new time.</summary>
    public void Restart() => Mark = TextKeyPass.FromStart;

    /// <summary>Whether <paramref name="pos"/> is before the mark (a loop's wrap, or a move the owner did not restart).</summary>
    public bool Backwards(double pos) => pos < Mark;

    /// <summary>The pass from the mark to <paramref name="pos"/> (not past <paramref name="limit"/>); the mark moves to
    /// <paramref name="pos"/> first, so a sink that calls <see cref="Restart"/> keeps its restart. False when the sink stopped
    /// the pass.</summary>
    public bool Advance<TSink>(IReadOnlyList<(double time, string text)> keys, double pos, bool wrap, ref TSink sink,
        double limit = double.PositiveInfinity) where TSink : struct, ITextKeySink
    {
        double from = Mark;
        Mark = pos;
        return TextKeyPass.Walk(keys, from, pos < limit ? pos : limit, wrap, ref sink);
    }
}
