using Ms2.Net.Extended;
using Ms2.Net.Wire;

namespace Ms2.Ui.Extended;

/// <summary>
/// The two damage meters as an extended server counts them (0xE010): the newest snapshot of each, what the player wants to see, and the
/// requests that follow from it. A meter is asked for when it is wanted, again when the server falls silent, and closed when snapshots still
/// come a while after it went. One breakdown is asked for at a time; the same one is asked for again only when the fight went on.
/// <para>How long a silence is before a meter is asked for again is not known of that server's own client; <see cref="SilentMs"/> is a slow
/// guess. What goes out by itself (a meter asked for, closed, or the same breakdown once more) goes out at most once in
/// <see cref="AgainMs"/>; what the player asks for is only kept from flooding: another breakdown at most once in <see cref="ChangeMs"/>, with
/// the last choice winning, and a reset at most once in <see cref="ResetMs"/>.</para>
/// </summary>
public sealed class SnapshotMeterBook
{
    public const int AgainMs = 3000, SilentMs = 5000, GoneMs = 2000, AnswerMs = 5000, ResetMs = 1000, ChangeMs = 500, QuietMs = 10000;
    const long Never = long.MinValue / 2;

    sealed class Side
    {
        public readonly MeterSnapshot Snapshot = new();
        public bool Has, Speaks, Wanted;
        public long Asked = Never, Heard = Never, Gone = Never, Closed = Never, Reset = Never, Since = Never;
        public int Version;
    }

    readonly Side[] sides = [new(), new()];
    public Func<long> Clock = static () => Environment.TickCount64;
    public Action<IOutPacket> Send = static _ => { };

    MeterQuestion? wanted, asked;
    MeterBreakdown answer;
    long askedAt = Never;
    int askedFight;
    bool waits;

    /// <summary>The newest snapshot; empty when none came for this field.</summary>
    public MeterSnapshot Of(MeterDialog dialog) => sides[(int)dialog].Snapshot;
    public bool Has(MeterDialog dialog) => sides[(int)dialog].Has;
    /// <summary>Goes up with every change of a snapshot.</summary>
    public int Version(MeterDialog dialog) => sides[(int)dialog].Version;
    /// <summary>Goes up with every change of <see cref="Answer"/> and <see cref="Waits"/>.</summary>
    public int Answers { get; private set; }

    /// <summary>Whether the meter shows the server's count. In a new field a server that has spoken before gets some time to do it again;
    /// one that then says nothing leaves the meter to the client's own records.</summary>
    public bool Counts(MeterDialog dialog)
    {
        var s = sides[(int)dialog];
        return s.Has || s.Speaks && Clock() - s.Since < QuietMs;
    }

    /// <summary>The breakdown the player looks at; null until its answer has come.</summary>
    public MeterBreakdown Answer => answer is { } a && a.Question == wanted ? a : null;
    /// <summary>Whether the answer to the breakdown the player looks at is still to come.</summary>
    public bool Waits => wanted != null && (waits || asked != wanted);

    /// <summary>Whether the meter's window is there; asked every frame.</summary>
    public void Want(MeterDialog dialog, bool there)
    {
        var s = sides[(int)dialog];
        if (s.Wanted == there) return;
        s.Wanted = there;
        // a window that comes asks at once, as far as the last request allows
        if (there) { s.Heard = Never; s.Since = Clock(); }
        else s.Gone = Clock();
    }

    /// <summary>The breakdown the player looks at, null for none.</summary>
    public void Look(MeterQuestion? question)
    {
        if (wanted == question) return;
        wanted = question;
        // one that was given up is asked for anew when the player comes back to it
        if (!waits && answer?.Question != asked) asked = null;
        Answers++;
    }

    public void Reset(MeterDialog dialog)
    {
        var s = sides[(int)dialog];
        long now = Clock();
        if (now - s.Reset < ResetMs) return;
        s.Reset = now;
        Send(new MeterRequest(MeterRequest.Reset, dialog));
    }

    public void Tick()
    {
        long now = Clock();
        for (int i = 0; i < sides.Length; i++)
        {
            var s = sides[i];
            if (!s.Wanted || now - s.Asked < AgainMs || now - s.Heard < SilentMs) continue;
            s.Asked = s.Heard = now;      // the silence is counted from the request too: a slow answer is not asked for twice
            Send(new MeterRequest(MeterRequest.Open, (MeterDialog)i));
        }
        if (waits && now - askedAt >= AnswerMs) { waits = false; Answers++; }
        if (waits || wanted is not { } q) return;
        int fight = sides[(int)q.Dialog].Snapshot.FightMs;
        if (now - askedAt < (asked == q ? AgainMs : ChangeMs) || asked == q && fight == askedFight) return;
        (asked, askedAt, askedFight, waits) = (q, now, fight, true);
        Answers++;
        Send(new MeterBreakdownRequest(q));
    }

    /// <summary>One packet; false when it is malformed, which leaves everything as it was.</summary>
    public bool Read(ReadOnlySpan<byte> body)
    {
        if (!MeterSnapshot.IsSnapshot(body, out var dialog)) return Answered(body);
        var s = sides[(int)dialog];
        if (!s.Snapshot.Read(body)) return false;
        long now = Clock();
        s.Has = s.Speaks = true;
        s.Heard = now;
        s.Version++;
        if (!s.Wanted && now - s.Gone >= GoneMs && now - s.Closed >= AgainMs)
        {
            s.Closed = now;
            Send(new MeterRequest(MeterRequest.Close, dialog));
        }
        return true;
    }

    bool Answered(ReadOnlySpan<byte> body)
    {
        if (!MeterBreakdown.TryRead(body, out var message)) return false;
        // a late one is as good as any, as long as nothing else has been asked for since
        if (message.Question != asked) return true;
        waits = false;
        answer = message;
        Answers++;
        return true;
    }

    /// <summary>Another field: its fights are others.</summary>
    public void NewField()
    {
        long now = Clock();
        foreach (var s in sides)
        {
            s.Snapshot.Empty();
            s.Has = false;
            s.Heard = Never;
            s.Since = now;
            s.Version++;
        }
        (asked, answer, waits) = (null, null, false);
        Answers++;
    }

    /// <summary>The connection is gone. What the player wants to see stays wanted.</summary>
    public void Clear()
    {
        NewField();
        foreach (var s in sides) (s.Speaks, s.Asked, s.Closed, s.Reset) = (false, Never, Never, Never);
        askedAt = Never;
    }
}
