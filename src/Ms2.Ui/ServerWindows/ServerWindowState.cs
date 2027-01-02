using System.Text.Json.Nodes;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2.Ui.ServerWindows;

/// <summary>What the client says in its own words, outside a window.</summary>
public enum ServerWindowSay : byte { NeedsNewerClient }

/// <summary>
/// The client's side of the server extension ServerWindows (docs/server-windows.md): which window is on the screen, which one waits as a
/// notice, and the rules a server is held to. It draws nothing and knows no node; the game asks it what to show, tells it what the player
/// did, and calls <see cref="Tick"/> once a frame. Nothing a server sends makes it throw.
/// </summary>
public sealed class ServerWindowState
{
    public const double AnswerWait = 5, CauseWait = 10, NoticeStands = 60, NoticesIn = 60, LineStands = 6, AgainEvery = 2, BodiesIn = 10, TroubleEvery = 1;
    public const int BodiesMost = 100, NoticesMost = 3;
    const int GoneKept = 32;

    readonly Action<IOutPacket> send;
    readonly Func<string> language;
    readonly Func<double> clock;
    readonly Dictionary<uint, (double At, string Entry)> acts = [];
    readonly Queue<double> bodies = new(), notices = new();
    readonly Queue<uint> gone = new();
    bool agreed, greeted;
    uint act;
    double talked = double.NegativeInfinity, used = double.NegativeInfinity;
    double lastAgain = double.NegativeInfinity, lastTick, noticeStood;
    uint againFor;      // the stale window whose Again waits for its time

    /// <param name="send">Sends to the game server.</param>
    /// <param name="language">The player's language, for the hello.</param>
    /// <param name="clock">Seconds that only go forward.</param>
    public ServerWindowState(Action<IOutPacket> send, Func<string> language, Func<double> clock)
    {
        this.send = send;
        this.language = language;
        this.clock = clock;
    }

    /// <summary>The seconds every time of these windows is counted in, by whoever shows them.</summary>
    public double Now => clock();

    /// <summary>A trade, a purchase or a scene is on the screen: nothing of a server comes over it.</summary>
    public Func<bool> Covered { get; set; } = () => false;
    /// <summary>The player fights or talks: a notice waits.</summary>
    public Func<bool> Engaged { get; set; } = () => false;
    public event Action<ServerWindowSay> Says;

    /// <summary>What the game menu shows of this server.</summary>
    public IReadOnlyList<(string Id, ServerText Title)> Menu { get; private set; } = [];
    /// <summary>Counts the changes of <see cref="Menu"/>.</summary>
    public int MenuVersion { get; private set; }
    public HeldWindow Shown { get; private set; }
    public HeldWindow Notice { get; private set; }
    /// <summary>The notice is on the screen now.</summary>
    public bool NoticeVisible => Notice != null && !Covered() && !Engaged();

    /// <summary>A new game connection. A resumed one is not new: its window goes on.</summary>
    public void Connected(ExtensionSet set)
    {
        Reset();
        agreed = set.Has(ServerExtension.ServerWindows);
    }

    /// <summary>The connection is gone, and with it everything a server showed.</summary>
    public void Reset()
    {
        FieldLeft();
        (agreed, greeted, act, againFor) = (false, false, 0, 0);
        lastAgain = double.NegativeInfinity;
        bodies.Clear();
        notices.Clear();
        gone.Clear();
        SetMenu([]);
    }

    /// <summary>The player leaves the field: the server forgets its windows by itself.</summary>
    public void FieldLeft()
    {
        Shown = Notice = null;
        acts.Clear();
        talked = used = double.NegativeInfinity;
        againFor = 0;
    }

    /// <summary>The player talked to an npc, or used an item: a window may follow from it.</summary>
    public void NpcTalked() => talked = clock();
    public void ItemUsed() => used = clock();

    public void Take(ServerWindowMessage message)
    {
        if (!agreed) return;
        switch (message)
        {
            case ServerWindowMessage.Offer m: Take(m); break;
            case ServerWindowMessage.Open m: Take(m); break;
            case ServerWindowMessage.Change m: Take(m); break;
            case ServerWindowMessage.Answer m: Take(m); break;
            case ServerWindowMessage.Close m: Drop(Held(m.Window), tell: false); break;
        }
    }

    void Take(ServerWindowMessage.Offer m)
    {
        if (m.ServerFormat == 0) return;
        if (!greeted)
        {
            greeted = true;
            send(new ServerWindowHello(ServerWindowMessage.Format, language(), WindowDescription.Kinds));
        }
        if (!Spend()) return;
        try { SetMenu(WindowReader.Offer(m.Json)); }
        catch (InvalidDataException ex) { Refused(ex); }
    }

    void SetMenu(IReadOnlyList<(string, ServerText)> entries)
    {
        if (entries.Count == Menu.Count && entries.SequenceEqual(Menu)) return;
        Menu = entries;
        MenuVersion++;
    }

    void Take(ServerWindowMessage.Open m)
    {
        double now = clock();
        var held = Held(m.Window);
        HeldWindow opened = null;
        try
        {
            if (greeted && !gone.Contains(m.Window) && Spend())
            {
                var tree = WindowReader.Tree(m.Json);
                if (held != null)
                {
                    var read = WindowReader.Window(tree);
                    if (read.Lacks == null)
                    {
                        held.Renew(m.Revision, tree, read, m.Json.Length, now);
                        return;
                    }
                    Says?.Invoke(ServerWindowSay.NeedsNewerClient);
                }
                else
                {
                    opened = new(m.Window, m.Revision, tree, m.Json.Length, now);
                    if (opened.Now.Lacks != null)
                    {
                        opened = null;
                        Says?.Invoke(ServerWindowSay.NeedsNewerClient);
                    }
                }
            }
        }
        catch (InvalidDataException ex) { Refused(ex); }
        if (opened == null)
        {
            if (held != null) Drop(held, tell: true);
            else SendClosed(m.Window);
        }
        else if (Caused(m, now, out string entry) && !Covered())
        {
            opened.Entry = entry;
            Show(opened);
        }
        else Announce(opened, now);
    }

    /// <summary>Shows a window of the client's own, made as a server describes one; a server's that is shown closes. Null, and nothing
    /// shown, while something covers the screen.</summary>
    public HeldWindow ShowOwn(JsonObject tree, OwnPress pressed)
    {
        ArgumentNullException.ThrowIfNull(pressed);
        if (Covered()) return null;
        Show(new HeldWindow(0, 0, tree, 0, clock()) { Own = pressed });
        return Shown;
    }

    /// <summary>The client's own window with other contents. What the player entered stays, unless it is to begin <paramref name="afresh"/>.</summary>
    public void RenewOwn(HeldWindow window, JsonObject tree, bool afresh)
    {
        if (window is not { IsOwn: true }) return;
        window.Renew(0, tree, WindowReader.Window(tree), 0, clock());
        if (afresh) window.Afresh();
    }

    /// <summary>The answer to a press in the client's own window: its buttons can be pressed again, and the line stands for a while.</summary>
    public void AnswerOwn(HeldWindow window, string text, bool done)
    {
        if (window is not { IsOwn: true }) return;
        while (window.Answered(0)) { }
        if (text.Length > 0 || !done) window.Say(new(text.Length > 0 ? new ServerText.Plain(text) : null, done), clock() + LineStands);
    }

    // the client did something a moment ago that this window follows from, and nothing followed from it yet
    bool Caused(ServerWindowMessage.Open m, double now, out string entry)
    {
        entry = null;
        switch (m.Cause)
        {
            case ServerWindowCause.Act:
                if (!acts.Remove(m.Act, out var done) || now - done.At > CauseWait) return false;
                entry = done.Entry;
                return true;
            case ServerWindowCause.Npc: return Once(ref talked, now);
            case ServerWindowCause.Item: return Once(ref used, now);
            default: return false;
        }
    }

    static bool Once(ref double at, double now)
    {
        bool fresh = now - at <= CauseWait;
        at = double.NegativeInfinity;
        return fresh;
    }

    void Show(HeldWindow window)
    {
        if (Shown != null) Drop(Shown, tell: true);
        Shown = window;
    }

    void Announce(HeldWindow window, double now)
    {
        while (notices.Count > 0 && now - notices.Peek() >= NoticesIn) notices.Dequeue();
        if (notices.Count >= NoticesMost) { SendClosed(window.Number); return; }
        notices.Enqueue(now);
        if (Notice != null) Drop(Notice, tell: true);
        Notice = window;
        noticeStood = 0;
    }

    void Take(ServerWindowMessage.Change m)
    {
        if (Held(m.Window) is not { } held) return;     // it was closed while the change was on its way
        if (!Spend()) { Drop(held, tell: true); return; }
        bool was = held.Stale;
        try { held.Change(m.Revision, m.Json, clock()); }
        catch (InvalidDataException ex)
        {
            if (!was) Refused(ex);
            Again(held.Number);
        }
    }

    // at most once in a while: what follows a lost change does not fit either, until the window comes whole
    void Again(uint window)
    {
        double now = clock();
        if (now - lastAgain < AgainEvery) { againFor = window; return; }
        lastAgain = now;
        againFor = 0;
        send(new ServerWindowAgain(window));
    }

    void Take(ServerWindowMessage.Answer m)
    {
        if (Held(m.Window) is not { } held || !held.Answered(m.Act)) return;
        ServerText text = null;
        try { text = WindowReader.Answer(m.Json); }
        catch (InvalidDataException ex) { Refused(ex); }
        if (text != null || !m.Done) held.Say(new(text, m.Done), clock() + LineStands);
    }

    /// <summary>The player chose an entry of the menu, or pressed its key: the window of that entry closes when it is the one shown.</summary>
    public void Ask(string entry)
    {
        if (!greeted || !Menu.Any(e => e.Id == entry)) return;
        if (Shown?.Entry == entry) { Close(); return; }
        double now = clock();
        foreach (var asked in acts.Values)
            if (asked.Entry == entry && now - asked.At < AnswerWait) return;        // the last ask is still out
        acts[++act] = (now, entry);
        send(new ServerWindowAsk(act, entry));
    }

    /// <summary>The player pressed a button of the shown window. Nothing goes out for one that is off or waits for its answer; one with a
    /// question asks first.</summary>
    public void Press(string part, string row, string button)
    {
        if (Shown is not { Question: null } window || window.Now.Button(part, row, button) is not { } pressed) return;
        if (!pressed.On)
        {
            if (pressed.Why != null) window.Say(new(pressed.Why, false), clock() + LineStands);
            return;
        }
        if (!window.Takes(part, row, pressed)) return;
        if (pressed.Asks) window.Ask(part, row, pressed);
        else Send(window, part, row, button, window.Revision, window.Values());
    }

    /// <summary>The player answers the open question.</summary>
    public void Answer(bool yes)
    {
        if (Shown is not { } window || window.TakeQuestion() is not { } asked || !yes) return;
        Send(window, asked.Part, asked.Row, asked.Button.Id, asked.Revision, asked.Values);
    }

    void Send(HeldWindow window, string part, string row, string button, uint revision, IReadOnlyList<(string Part, int Value)> values)
    {
        double now = clock();
        if (window.Own is { } own)
        {
            window.Out(part, row, button, 0, now + AnswerWait);
            own(part, row, button, values);
            return;
        }
        acts[++act] = (now, null);
        window.Out(part, row, button, act, now + AnswerWait);
        send(new ServerWindowPress(act, window.Number, revision, part, row, button, values));
    }

    /// <summary>The player closes the shown window.</summary>
    public void Close() => Drop(Shown, tell: true);

    /// <summary>The player pressed the notice, or put it away.</summary>
    public void TakeNotice()
    {
        if (Notice is not { } window) return;
        Notice = null;
        Show(window);
    }

    public void LeaveNotice() => Drop(Notice, tell: true);

    /// <summary>Once a frame.</summary>
    public void Tick()
    {
        if (!agreed)
        {
            Shown?.Tick(clock());       // the client's own stands with every server
            return;
        }
        double now = clock(), passed = now - lastTick;
        lastTick = now;
        Shown?.Tick(now);
        if (Notice != null)
        {
            Notice.Tick(now);
            // a long pause of the client is no time a notice stood
            if (NoticeVisible && (noticeStood += Math.Min(passed, 1)) >= NoticeStands) LeaveNotice();
        }
        if (againFor != 0)
        {
            if (Held(againFor) is not { Stale: true }) againFor = 0;
            else if (now - lastAgain >= AgainEvery) Again(againFor);
        }
        if (acts.Count > 0)
            foreach (var (number, done) in acts)
                if (now - done.At > CauseWait) acts.Remove(number);
    }

    // one of the server's: the client's own has no number a server could mean
    HeldWindow Held(uint window) => Shown is { IsOwn: false } && Shown.Number == window ? Shown : Notice?.Number == window ? Notice : null;

    void Drop(HeldWindow window, bool tell)
    {
        if (window == null) return;
        if (Shown == window) Shown = null;
        if (Notice == window) Notice = null;
        if (window.IsOwn) return;
        if (tell) SendClosed(window.Number);
        else Forget(window.Number);
    }

    void SendClosed(uint window)
    {
        Forget(window);
        send(new ServerWindowClosed(window));
    }

    void Forget(uint window)
    {
        if (gone.Contains(window)) return;
        if (gone.Count == GoneKept) gone.Dequeue();
        gone.Enqueue(window);
    }

    // reading a body costs: a server has so many in a while
    bool Spend()
    {
        double now = clock();
        while (bodies.Count > 0 && now - bodies.Peek() >= BodiesIn) bodies.Dequeue();
        if (bodies.Count >= BodiesMost) return false;
        bodies.Enqueue(now);
        return true;
    }

    string trouble;
    int troubles;
    double troubled = double.NegativeInfinity;

    /// <summary>A packet or its body did not read.</summary>
    public void Refused(Exception ex) => (trouble, troubles) = (ex.Message, troubles + 1);

    /// <summary>What did not read since the last time, for the log: a line a second at most, however much a server sends.</summary>
    public string TakeTrouble()
    {
        double now = clock();
        if (troubles == 0 || now - troubled < TroubleEvery) return null;
        string say = troubles == 1 ? trouble : $"{trouble} ({troubles} since the last line)";
        (trouble, troubles, troubled) = (null, 0, now);
        return say;
    }
}
