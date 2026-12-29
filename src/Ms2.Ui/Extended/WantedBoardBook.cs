using Ms2.Net.Extended;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;

namespace Ms2.Ui.Extended;

/// <summary>What happened to the wanted board.</summary>
public enum WantedChange { Opened, Updated, Closed, Waiting }

/// <summary>
/// The wanted board as the game server the character is on posts it (<see cref="WantedBoardMessage"/>), and the requests to it. The server
/// opens the board, says each change and checks what is taken and claimed; an update without an open board changes nothing. A request
/// goes out once: it is over when the notice changes, or after some seconds without an answer.
/// </summary>
public sealed class WantedBoardBook
{
    /// <summary>The notices the window has room for.</summary>
    public const int Shown = 8;

    /// <summary>The milliseconds the countdowns and the requests run on.</summary>
    public Func<long> Clock = static () => Environment.TickCount64;
    public Action<IOutPacket> Send = static _ => { };
    public event Action<WantedChange> Changed;

    readonly OnceEach asked = new();
    const int Talk = 0;         // the talk's place among the requests; a quest's number is above 0
    WantedNotice[] notices = [];
    long receivedAt;
    int nextSeconds;
    int last;                   // the notice asked about since the server's last word, 0: none

    public WantedBoardBook()
    {
        asked.Now = () => Clock();
        asked.Gone = id => { if (id != Talk) Changed?.Invoke(WantedChange.Waiting); };
    }

    /// <summary>The server's board is open.</summary>
    public bool IsOpen { get; private set; }
    public IReadOnlyList<WantedNotice> Notices => notices;
    public int NextSeconds => Left(nextSeconds);
    /// <summary>The seconds until a notice's field boss comes, 0 when it is there.</summary>
    public int SpawnSeconds(in WantedNotice n) => Left(n.BossSpawnSeconds);
    int Left(int seconds) => (int)Math.Max(0, seconds - (Clock() - receivedAt) / 1000);

    /// <summary>The notices the character has taken and not yet claimed.</summary>
    public int Held { get { int n = 0; foreach (var e in notices) if (e.State is WantedState.InProgress or WantedState.Ready) n++; return n; } }

    public WantedNotice? Find(int quest)
    {
        foreach (var n in notices) if (n.QuestId == quest) return n;
        return null;
    }

    public void Apply(WantedBoardMessage m)
    {
        if (m.Kind == WantedBoardMessage.Close)
        {
            asked.Clear();
            if (IsOpen) Shut();
            return;
        }
        bool opens = m.Kind == WantedBoardMessage.Open;
        if (!opens && !IsOpen) return;
        var now = Fit(m.Notices);
        if (opens) asked.Clear();
        else asked.Clear(id => id == Talk || Find(id)?.State != State(now, id));
        (notices, nextSeconds, receivedAt, IsOpen, last) = (now, m.NextSeconds, Clock(), true, 0);
        Changed?.Invoke(opens ? WantedChange.Opened : WantedChange.Updated);

        static WantedState? State(WantedNotice[] list, int quest)
        {
            foreach (var n in list) if (n.QuestId == quest) return n.State;
            return null;
        }
    }

    /// <summary>The notices there is room for, each quest once: claimed ones make room first, from the end.</summary>
    static WantedNotice[] Fit(WantedNotice[] all)
    {
        var seen = new HashSet<int>();
        var list = new List<WantedNotice>(all.Length);
        foreach (var n in all) if (seen.Add(n.QuestId)) list.Add(n);
        for (int i = list.Count - 1; i >= 0 && list.Count > Shown; i--) if (list[i].State == WantedState.Claimed) list.RemoveAt(i);
        if (list.Count > Shown) list.RemoveRange(Shown, list.Count - Shown);
        return [.. list];
    }

    /// <summary>Whoever shows the board begins to listen. One the server opened before that, while the map loaded, has no window: it is given
    /// back, or the npc could not be asked for it again.</summary>
    public void Show(Action<WantedChange> by)
    {
        Leave();
        Changed += by;
    }

    // ---- the requests

    /// <summary>The player talks to the board; its answer opens the window. Nothing while the board is open or was just asked for.</summary>
    public void TalkTo(int npcObject)
    {
        if (!IsOpen && asked.Begin(Talk)) Send(new WantedBoardRequest(WantedBoardRequest.Open, npcObject));
    }

    /// <summary>An answer about the notice is still out.</summary>
    public bool Waits(int quest) => asked.Out(quest);
    /// <summary>The server has said nothing since the last request: no other goes out, as the movie has it.</summary>
    public bool Busy => last != 0 && asked.Out(last);

    public bool Take(int quest) => Ask(quest, WantedState.Open, WantedBoardRequest.Take);
    public bool Claim(int quest) => Ask(quest, WantedState.Ready, WantedBoardRequest.Claim);

    bool Ask(int quest, WantedState from, byte command)
    {
        if (!IsOpen || Busy || Find(quest)?.State != from || !asked.Begin(quest)) return false;
        last = quest;
        Send(new WantedBoardRequest(command, quest));
        Changed?.Invoke(WantedChange.Waiting);
        return true;
    }

    /// <summary>The player closed the window, which the server is told once.</summary>
    public void Leave()
    {
        if (!IsOpen) return;
        Shut();
        Send(new WantedBoardRequest(WantedBoardRequest.Close));
    }

    /// <summary>Each frame: requests nobody answered are given up.</summary>
    public void Tick() => asked.Expire();

    /// <summary>The game connection closed.</summary>
    public void Clear()
    {
        asked.Clear();
        if (IsOpen) Shut();
    }

    void Shut()
    {
        (IsOpen, notices, nextSeconds) = (false, [], 0);
        asked.Clear();
        Changed?.Invoke(WantedChange.Closed);
    }
}
