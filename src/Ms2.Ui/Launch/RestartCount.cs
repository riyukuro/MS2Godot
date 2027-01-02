using Ms2.Net;
using Ms2.Net.Packets;

namespace Ms2.Ui.Launch;

/// <summary>What the count has to say in the chat.</summary>
public enum RestartSay
{
    /// <summary>A restart is announced.</summary>
    Planned,
    /// <summary>It comes at another time than was said.</summary>
    Moved,
    /// <summary>It does not come.</summary>
    Ended,
    /// <summary>It is near: said at <see cref="RestartCount.Marks"/>.</summary>
    Soon,
}

/// <summary>
/// An announced restart while the player is in the game (docs/planned-restarts.md): when it comes, the words on the way to it, and
/// the note the client asks for, with which it logs in again afterwards. It has no looks and no connection of its own.
/// </summary>
public sealed class RestartCount : IDisposable
{
    /// <summary>The seconds before the restart at which the chat tells of it again.</summary>
    public static readonly int[] Marks = { 600, 300, 60 };
    /// <summary>A connection that ends this near before the restart ended because of it.</summary>
    public const int NearMs = 60_000;
    /// <summary>The note is asked for this long after the plan came at the earliest, and again after so long without an answer.</summary>
    const int AskAfterMs = 1000, AskAgainMs = 10_000;
    const int MaxAsks = 3;
    /// <summary>A time that moves by less than this is the same time: what is left was measured twice.</summary>
    const int SameMs = 5000;

    /// <summary>Milliseconds of the day's clock, not of one that stands still while a phone sleeps.</summary>
    public Func<long> Now = () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    /// <summary>0 to 1.</summary>
    public Func<double> Chance = Random.Shared.NextDouble;
    public Action<RestartNoteRequest> Ask = _ => { };
    /// <summary>Null while there is no chat to say it in: the last word is then held for <see cref="SayHeld"/>.</summary>
    public Action<RestartSay> Say;

    byte[] plan;
    ReturnNote note;
    long askAt;
    int asks;
    int mark;       // how many of the marks are behind
    bool folded, foldedLast;
    RestartSay? held;
    const int LastSeconds = 60;

    public bool Planned => plan != null;
    /// <summary>When the server stops, by <see cref="Now"/>.</summary>
    public long DueAt { get; private set; }
    /// <summary>When it is expected back.</summary>
    public long BackAt { get; private set; }
    public int SpreadSeconds { get; private set; }
    public string Reason { get; private set; } = "";
    /// <summary>The server has said that it stops now.</summary>
    public bool IsDown { get; private set; }
    /// <summary>Seconds until it stops, rounded up; 0 once it is time.</summary>
    public int Left => plan == null ? 0 : (int)Math.Max(0, (DueAt - Now() + 999) / 1000);
    /// <summary>The line on the screen stands: the player has not folded it away, or its last minute began since.</summary>
    public bool Shown => plan != null && !(folded && (foldedLast || Left > LastSeconds));
    public bool HasNote => note is { Ready: true };
    /// <summary>A connection that ends now ends because of the restart.</summary>
    public bool Near => plan != null && (IsDown || Now() >= DueAt - NearMs);
    /// <summary>The server's word with which it sends its players away: after <see cref="RestartDown"/> it comes at once, and the restart is
    /// what it is about. The way to the login screen it asks for is the wait's.</summary>
    public bool Explains(NoticeMessage n) => IsDown && n.EndsEntry(keyed: true);

    public void Take(RestartMessage said)
    {
        switch (said)
        {
            case RestartPlanned p: TakePlan(p); break;
            case RestartEnded:
                if (plan == null) break;
                bool heard = held != RestartSay.Planned;
                Clear();
                if (heard) Tell(RestartSay.Ended);      // who never heard of it does not hear that it is off
                break;
            case RestartDown d:
                if (!Same(d.PlanId)) { Clear(); plan = d.PlanId; note = new ReturnNote(d.PlanId); }      // came in while the server was stopping already: too late to ask for it
                IsDown = true;
                DueAt = Math.Min(DueAt == 0 ? long.MaxValue : DueAt, Now());
                BackAt = Now() + d.DownSeconds * 1000L;
                SpreadSeconds = d.SpreadSeconds;
                break;
            case RestartNote n: if (Same(n.PlanId)) note?.Take(n); break;
        }
    }

    void TakePlan(RestartPlanned p)
    {
        long due = Now() + p.MsLeft;
        bool same = Same(p.PlanId), moved = same && Math.Abs(due - DueAt) > SameMs;
        if (!same)
        {
            Clear();
            plan = p.PlanId;
            note = new ReturnNote(p.PlanId);
        }
        if (!same || moved)
        {
            DueAt = due;
            folded = false;
            mark = 0;
            while (mark < Marks.Length && Left <= Marks[mark] + 30) mark++;      // what is just being said is not said again at once
        }
        (BackAt, SpreadSeconds, Reason, IsDown) = (DueAt + p.DownSeconds * 1000L, p.SpreadSeconds, p.Reason, false);
        if (note is { Ready: false })
        {
            // everybody gets the plan in the same moment: each asks at one of their own
            asks = 0;
            askAt = Now() + AskAfterMs + (long)(Chance() * Math.Min(5000 + p.SpreadSeconds * 100L, Math.Max(0, p.MsLeft / 2 - AskAfterMs)));
        }
        if (!same) Tell(RestartSay.Planned); else if (moved) Tell(RestartSay.Moved);
    }

    /// <summary>The player puts the line away: it comes again for the last minute, and when the time changes.</summary>
    public void Fold() => (folded, foldedLast) = (true, IsDown || Left <= LastSeconds);

    /// <summary>The player asks for it: the whole sentence again.</summary>
    public void SayAgain() { if (plan != null) Tell(RestartSay.Planned); }

    void Tell(RestartSay what)
    {
        if (Say == null) held = what;
        else Say(what);
    }

    /// <summary>The chat is there: what came before it, as it stands now.</summary>
    public void SayHeld()
    {
        if (held is not { } what || Say == null) return;
        held = null;
        // the first a player hears of it is the whole of it
        if (what == RestartSay.Ended || plan != null) Say(what == RestartSay.Ended ? what : RestartSay.Planned);
    }

    /// <summary>Once a frame.</summary>
    public void Tick()
    {
        if (plan == null || IsDown) return;
        long now = Now();
        if (note is { Ready: false } && asks < MaxAsks && now >= askAt && now < DueAt)
        {
            asks++;
            askAt = now + AskAgainMs;
            Ask(note.Request());
        }
        bool say = false;
        for (int left = Left; mark < Marks.Length && left <= Marks[mark]; mark++) say = left > 0;
        if (say) Tell(RestartSay.Soon);
    }

    /// <summary>The note, for the one who waits now: it is theirs to dispose. One the server never answered is not <see cref="ReturnNote.Ready"/>:
    /// with it the wait can ask when the plan is over, and not log in. Null without a plan.</summary>
    public ReturnNote TakeNote()
    {
        var mine = note;
        note = null;
        return mine;
    }

    /// <summary>No restart, and no note of one.</summary>
    public void Clear()
    {
        note?.Dispose();
        (plan, note, DueAt, BackAt, SpreadSeconds, Reason, IsDown, asks, askAt, mark, folded, held) = (null, null, 0, 0, 0, "", false, 0, 0, 0, false, null);
    }

    public void Dispose() => Clear();

    bool Same(byte[] id) => plan != null && plan.AsSpan().SequenceEqual(id);
}
