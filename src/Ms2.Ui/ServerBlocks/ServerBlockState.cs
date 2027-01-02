using Ms2.Net.Packets;
using Ms2.Ui.ServerWindows;

namespace Ms2.Ui.ServerBlocks;

/// <summary>
/// The panels, marks and words that servers have given (docs/server-blocks.md), from every <see cref="ServerBlockSource"/>, and the
/// limits they are held to. It draws nothing and knows no node; the game asks it what is there, tells it what the player did, and calls
/// <see cref="Tick"/> once a frame while <see cref="Any"/>. Nothing a source sends makes it throw, and a limit that is passed costs
/// the one thing that passed it. What is on the screen and its rates count over all sources together; a flood counts against the one
/// it comes from.
/// </summary>
public sealed class ServerBlockState
{
    /// <summary>The seconds that what was there stands after a change of channel without a loading screen, for the new server to show its own.</summary>
    public const double HoldOver = 5;

    readonly ServerBlockTable table;
    readonly Func<double> clock;
    readonly PressGate gate;
    readonly ServerTrouble trouble;
    readonly List<HeldPanel> panels = [];
    readonly Dictionary<(ServerBlockSource Source, uint Id), HeldMark> marks = [];
    readonly List<HeldWord> words = [];     // the newest last
    readonly List<ServerBlockSource> open = [];
    readonly Queue<double> shows = new();
    readonly ServerBlockAllowance valueBytes = new(ServerBlockLimits.ValuesPerSecond, ServerBlockLimits.ValuesAtOnce);
    readonly ServerBlockAllowance markBytes = new(ServerBlockLimits.MarksPerSecond, ServerBlockLimits.MarksAtOnce);
    readonly ServerBlockAllowance wordOrders = new(ServerBlockLimits.WordsPerSecond, ServerBlockLimits.WordsAtOnce);
    bool marksFresh;
    double heldUntil = double.PositiveInfinity, marksDrawAt = double.NegativeInfinity, markEnds = double.PositiveInfinity;
    uint ids;

    sealed record HeldWord(ServerBlockSource Source, ServerBlockWord Word, object Value, int Bytes)
    {
        public bool HeldOver;
    }

    /// <param name="gate">The gate for presses, one with the windows of the server.</param>
    /// <param name="clock">Seconds that only go forward.</param>
    public ServerBlockState(ServerBlockTable table, PressGate gate, Func<double> clock)
    {
        this.table = table;
        this.gate = gate;
        this.clock = clock;
        trouble = new(clock);
    }

    /// <summary>The map the player is on.</summary>
    public Func<int> Map { get; set; } = () => 0;

    /// <summary>Where each button is and since when; whoever draws the panels tells it.</summary>
    public ButtonLooks Looks { get; } = new();
    /// <summary>The sources that may give blocks now.</summary>
    public IReadOnlyList<ServerBlockSource> Open => open;
    /// <summary>All that is held. What belongs to a source the player has switched off is not drawn.</summary>
    public IReadOnlyList<HeldPanel> Panels => panels;
    /// <summary>Counts when a panel comes, goes or is another.</summary>
    public int PanelsVersion { get; private set; }
    /// <summary>All that is held, also of a source that is off.</summary>
    public IReadOnlyCollection<HeldMark> Marks => marks.Values;
    /// <summary>Counts when the marks are to be drawn again: at most ten times a second.</summary>
    public int MarksVersion { get; private set; }
    public int WordsVersion { get; private set; }
    /// <summary>Something of the server is here.</summary>
    public bool Any => panels.Count > 0 || marks.Count > 0 || words.Count > 0;

    /// <summary>The value of a word, the newest when several sources set it, or null while none has.</summary>
    public object Word(string name)
    {
        for (int i = words.Count - 1; i >= 0; i--)
            if (words[i].Source.On && words[i].Word.Name == name) return words[i].Value;
        return null;
    }

    /// <summary>The panel that fills a place: the newest when several sources do.</summary>
    public HeldPanel Filling(string place)
    {
        if (!wishes.ShowsPanels) return null;
        HeldPanel newest = null;
        foreach (var p in panels)
            if (p.Source.On && p.Now.Place.Name == place && (newest == null || p.Id > newest.Id)) newest = p;
        return newest;
    }

    /// <summary>A new game connection: every source is closed until <see cref="Opens"/>. <paramref name="held"/>: after a change of
    /// channel without a loading screen, where what is there stands a little while. A resumed connection is not new and everything of
    /// it goes on.</summary>
    public void Connected(bool held = false)
    {
        if (!held) Clear();
        else if (Any)
        {
            foreach (var p in panels) p.HeldOver = true;
            foreach (var m in marks.Values) m.HeldOver = true;
            foreach (var w in words) w.HeldOver = true;
            heldUntil = clock() + HoldOver;
        }
        foreach (var source in open) source.IsOpen = false;
        open.Clear();
        shows.Clear();
        valueBytes.Fill();
        markBytes.Fill();
        wordOrders.Fill();
    }

    /// <summary>The source may give blocks from now on: for the wire when the connection agreed on ServerBlocks, for another by its own rule.</summary>
    public void Opens(ServerBlockSource source)
    {
        if (source.IsOpen) return;
        source.IsOpen = true;
        source.Renew();
        open.Add(source);
    }

    /// <summary>The source gives no more, and everything of it goes.</summary>
    public void Closes(ServerBlockSource source)
    {
        source.IsOpen = false;
        open.Remove(source);
        DropPanels(p => p.Source == source);
        DropMarks(m => m.Source == source);
        DropWords(w => w.Source == source);
    }

    /// <summary>What the player lets servers show (the option page "From the server"). No server is told of it: a panel it hides is not
    /// shown, as one behind a window is not. What is hidden is kept, and is there again at once.</summary>
    public ServerBlockWishes Wishes
    {
        get => wishes;
        set
        {
            if (wishes == value) return;
            (bool panels, bool marks) = (wishes.ShowsPanels, wishes.ShowsMarks);
            wishes = value;
            if (wishes.ShowsPanels != panels) PanelsVersion++;
            if (wishes.ShowsMarks != marks) MarksVersion++;
        }
    }
    ServerBlockWishes wishes = ServerBlockWishes.All;

    public bool Shows(HeldPanel panel) => panel.Source.On && wishes.ShowsPanels;
    public bool Shows(HeldMark mark) => mark.Source.On && wishes.ShowsMarks;

    /// <summary>There is something "hide all" hides or brings back; words are none of it.</summary>
    public bool CanHide => panels.Count > 0 || marks.Count > 0;

    /// <summary>The player switches a source on or off. It is not told, and what it gives while off is kept as long as nothing else needs the room.</summary>
    public void Switch(ServerBlockSource source, bool on)
    {
        if (source.On == on) return;
        source.On = on;
        PanelsVersion++;
        MarksVersion++;
        WordsVersion++;
    }

    /// <summary>The connection is gone, and with it everything a source gave.</summary>
    public void Reset() => Connected();

    void Clear()
    {
        if (panels.Count > 0) PanelsVersion++;
        panels.Clear();
        Looks.Clear();
        ClearMarks();
        if (words.Count > 0) WordsVersion++;
        words.Clear();
        heldUntil = double.PositiveInfinity;
    }

    void ClearMarks()
    {
        if (marks.Count > 0) MarksVersion++;
        marks.Clear();
        (marksFresh, markEnds) = (false, double.PositiveInfinity);
    }

    /// <summary>The player leaves the map: what belongs to it goes, all marks with it.</summary>
    public void FieldLeft()
    {
        DropPanels(p => p.ForMap);
        ClearMarks();
        DropWords(w => w.Word.ForMap);
        foreach (var source in open) source.MarksShut = false;
    }

    public void Take(ServerBlockSource source, ServerBlockMessage message)
    {
        if (!source.IsOpen || message == null) return;
        if (message.LeftOut > 0) trouble.Add($"{message.LeftOut} entries over a limit in a packet");
        try
        {
            switch (message)
            {
                case ServerBlockMessage.Show m: Take(source, m); break;
                case ServerBlockMessage.Values m: Take(source, m); break;
                case ServerBlockMessage.Hide m: DropPanels(p => p.Source == source && p.Number == m.Panel); break;
                case ServerBlockMessage.Marks m: Take(source, m); break;
                case ServerBlockMessage.Word m: Take(source, m); break;
            }
        }
        catch (InvalidDataException ex) { Refused(ex); }
    }

    HeldPanel Held(ServerBlockSource source, uint number)
    {
        foreach (var p in panels)
            if (p.Source == source && p.Number == number) return p;
        return null;
    }

    // what goes first when there is no room for a new one
    static bool Spare(ServerBlockSource source, bool heldOver) => heldOver || !source.On;

    void DropPanels(Predicate<HeldPanel> which)
    {
        if (panels.RemoveAll(which) > 0) PanelsVersion++;
    }

    void Take(ServerBlockSource source, ServerBlockMessage.Show m)
    {
        double now = clock();
        var old = Held(source, m.Panel);
        if (old != null && Floods(old, now, m.Bytes)) return;
        while (shows.Count > 0 && now - shows.Peek() >= ServerBlockLimits.ShowsIn) shows.Dequeue();
        if (shows.Count >= ServerBlockLimits.Shows) { trouble.Add("more panels than one may show in a while"); return; }
        shows.Enqueue(now);
        ServerBlockPanel read;
        byte[] json;
        try
        {
            json = m.Pack == null ? m.Json : source.PackPanel(m.Pack) ?? throw new InvalidDataException($"the panel '{m.Pack}', which the server's pack does not have");
            read = ServerBlockReader.Panel(table, json);
            // the filling of a place takes the place of the one before, whatever its number
            if (!read.Place.IsHud) DropPanels(p => p != old && p.Source == source && p.Now.Place.Name == read.Place.Name);
            if (Lacks(read, json.Length, old) != null) DropPanels(p => p != old && Spare(p.Source, p.HeldOver));
            if (Lacks(read, json.Length, old) is { } room) throw new InvalidDataException(room);
        }
        catch (InvalidDataException)
        {
            // the server goes on with the new one, so the old one means nothing any more
            DropPanels(p => p == old);
            throw;
        }
        var held = new HeldPanel(source, old?.Id ?? ++ids, m, read, json.Length);
        if (old == null) panels.Add(held);
        else
        {
            if (!old.HeldOver) (held.Flood, held.Seen, held.ToldSeen, held.ToldAt) = (old.Flood, old.Seen, old.ToldSeen, old.ToldAt);
            panels[panels.IndexOf(old)] = held;
        }
        PanelsVersion++;
    }

    // why there is no room for one more beside the others, or null
    string Lacks(ServerBlockPanel one, int bytes, HeldPanel old)
    {
        int count = one.Count, same = 0;
        foreach (var p in panels)
        {
            if (p == old) continue;
            bytes += p.Bytes;
            count += p.Now.Count;
            if (p.Now.Place.IsHud == one.Place.IsHud) same++;
        }
        return bytes > ServerBlockLimits.HeldBodies ? "more bytes in all panels than they may have"
            : count > ServerBlockLimits.ValueNumbers ? "more values in all panels than they may have"
            : same >= (one.Place.IsHud ? ServerBlockLimits.HudPanels : ServerBlockLimits.Places) ? "one panel more than there may be" : null;
    }

    // four times what one may send, for five seconds: the panel goes
    bool Floods(HeldPanel panel, double now, int bytes)
    {
        const int packets = (int) (ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn / ServerBlockLimits.ValuesEvery);
        const int most = ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn * ServerBlockLimits.ValuesPerSecond;
        bool one = panel.Flood.Add(now, bytes, packets, int.MaxValue), all = panel.Source.ValueFlood.Add(now, bytes, int.MaxValue, most);
        if (!one && !all) return false;
        if (all) panel.Source.ValueFlood.Clear();
        DropPanels(p => p == panel);
        trouble.Add($"a flood for panel {panel.Number}, which is closed");
        return true;
    }

    void Take(ServerBlockSource source, ServerBlockMessage.Values m)
    {
        double now = clock();
        valueBytes.Take(now, m.Bytes);
        if (Held(source, m.Panel) is not { HeldOver: false } panel || Floods(panel, now, m.Bytes)) return;
        if (panel.State != m.State) return;     // they were on their way when the panel became another
        int lost = 0;
        foreach (ref readonly var value in m.Each.AsSpan())
            if (!panel.Set(value)) lost++;
        if (lost > 0) trouble.Add($"{lost} values panel {panel.Number} does not declare");
        Draw(panel, now);
    }

    // the last values always get to the screen, only not each on its own
    void Draw(HeldPanel panel, double now)
    {
        if (!panel.Fresh || now < panel.DrawAt || valueBytes.Left(now) < 0) return;
        panel.Fresh = false;
        panel.DrawAt = now + ServerBlockLimits.ValuesEvery;
        panel.ValuesVersion++;
    }

    void Take(ServerBlockSource source, ServerBlockMessage.Marks m)
    {
        double now = clock();
        if (source.MarksShut) return;
        const int packets = (int) (ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn / ServerBlockLimits.MarksEvery + 0.5);
        if (source.MarkFlood.Add(now, m.Bytes, packets, ServerBlockLimits.FloodTimes * ServerBlockLimits.FloodIn * ServerBlockLimits.MarksPerSecond))
        {
            DropMarks(m => m.Source == source);
            source.MarkFlood.Clear();
            source.MarksShut = true;
            trouble.Add("a flood of marks, which are off until the next map");
            return;
        }
        markBytes.Take(now, m.Bytes);
        int map = Map(), bad = 0;
        foreach (ref readonly var one in m.Each.AsSpan())
            switch (one.Does)
            {
                case ServerBlockMark.Act.Put:
                    marksFresh |= marks.Remove((source, one.Id));       // one that does not read leaves nothing of the old one
                    if (bad == ServerBlockLimits.BadMarks) break;
                    try { Put(source, one.Id, ServerBlockReader.Mark(table, one.Id, one.Json, map), now); }
                    catch (InvalidDataException ex)
                    {
                        Refused(ex);
                        if (++bad == ServerBlockLimits.BadMarks) trouble.Add("a packet of marks that do not read, of which the rest is left out");
                    }
                    break;
                case ServerBlockMark.Act.Move:
                    if (!marks.TryGetValue((source, one.Id), out var mark) || mark.HeldOver || mark.Now.Object != 0) break;
                    (mark.X, mark.Y, mark.Z) = (one.X, one.Y, one.Z);
                    marksFresh = true;
                    break;
                case ServerBlockMark.Act.Remove: marksFresh |= marks.Remove((source, one.Id)); break;
                case ServerBlockMark.Act.RemoveAll: DropMarks(m => m.Source == source); break;
            }
        DrawMarks(now);
    }

    void Put(ServerBlockSource source, uint id, ServerBlockMarkBody body, double now)
    {
        int most = body.OnTag ? ServerBlockLimits.MarksOnTags : ServerBlockLimits.MarksAtPlaces;
        if (marks.Count >= most && Like(body) >= most)
        {
            DropMarks(m => Spare(m.Source, m.HeldOver));
            if (Like(body) >= most) { trouble.Add("one mark more than there may be"); return; }
        }
        double ends = body.Seconds > 0 ? now + body.Seconds : double.PositiveInfinity;
        markEnds = Math.Min(markEnds, ends);
        marks[(source, id)] = new()
        {
            Source = source, Id = id, Now = body, X = body.X, Y = body.Y, Z = body.Z, Ends = ends,
            Through = body.Through && marks.Values.Count(m => m.Through) < ServerBlockLimits.MarksThrough,
        };
        marksFresh = true;
    }

    int Like(ServerBlockMarkBody body)
    {
        int n = 0;
        foreach (var m in marks.Values)
            if (m.Now.OnTag == body.OnTag) n++;
        return n;
    }

    void DropMarks(Predicate<HeldMark> which)
    {
        foreach (var (key, mark) in marks)
            if (which(mark)) marksFresh |= marks.Remove(key);    // allowed while a dictionary is walked
    }

    /// <summary>The player came to a mark that goes then.</summary>
    public void Reached(HeldMark mark) => marksFresh |= marks.Remove((mark.Source, mark.Id));

    void DrawMarks(double now)
    {
        if (!marksFresh || now < marksDrawAt || markBytes.Left(now) < 0) return;
        marksFresh = false;
        marksDrawAt = now + ServerBlockLimits.MarksEvery;
        MarksVersion++;
    }

    void Take(ServerBlockSource source, ServerBlockMessage.Word m)
    {
        if (!wordOrders.One(clock())) { trouble.Add("more words than one may send in a second"); return; }
        Set(source, m);
    }

    /// <summary>The words of a source's pack, when its connection opens. They come from the disk once, so they count to no rate.</summary>
    public void Take(ServerBlockSource source, ServerBlockPack pack)
    {
        IReadOnlyList<ServerBlockMessage.Word> all;
        try { all = pack.Words(); }
        catch (InvalidDataException ex) { Refused(ex); return; }
        foreach (var word in all)
            try { Set(source, word); }
            catch (InvalidDataException ex) { Refused(ex); }
    }

    void Set(ServerBlockSource source, ServerBlockMessage.Word m)
    {
        if (table.WordOf(m.Name) is not { } word) throw new InvalidDataException($"the word '{m.Name}', which this client does not have");
        DropWords(w => w.Source == source && w.Word == word);       // also when the new one does not read: the server counts on the old one no more
        if (m.Back) return;
        object value = ServerBlockReader.Word(word, m.Json);
        if (WordBytes() + m.Json.Length > ServerBlockLimits.WordBodies)
        {
            DropWords(w => Spare(w.Source, w.HeldOver));
            if (WordBytes() + m.Json.Length > ServerBlockLimits.WordBodies) throw new InvalidDataException("more bytes in all words than they may have");
        }
        words.Add(new(source, word, value, m.Json.Length));
        WordsVersion++;
    }

    int WordBytes() => words.Sum(w => w.Bytes);

    void DropWords(Predicate<HeldWord> which)
    {
        if (words.RemoveAll(which) > 0) WordsVersion++;
    }

    /// <summary>The player pressed a button. It goes out only for one that is on the screen and on, by the rules of <see cref="PressGate"/>.</summary>
    /// <param name="began">When the touch or click began, in the time of the gate.</param>
    /// <param name="handed">What stands in the panel's numbers and choices, and what the place has to hand over. Nothing else of it goes
    /// out, and without all the place owes nothing does.</param>
    public bool Press(HeldPanel panel, string part, string row, string button, double began, IReadOnlyDictionary<string, ServerBlockHanded> handed = null)
    {
        if (panel is not { HeldOver: false, Source.IsOpen: true } || !Shows(panel) || !panels.Contains(panel) || panel.Now.Button(part, row, button) is not { On: true }) return false;
        var gives = new List<ServerBlockHanded>();
        foreach (var entry in panel.Now.Entries)
        {
            long? own = handed != null && handed.TryGetValue(entry.Id, out var entered) && entered.Text == null ? entered.Whole : null;
            gives.Add(new(entry.Id, entry switch
            {
                ServerPart.Number n => n.Near(own ?? n.Value),
                ServerPart.Choice c => own is >= 0 && own < c.Options.Count ? own.Value : c.Value,
                _ => 0,
            }));
        }
        foreach (string name in panel.Now.Place.Hands)
        {
            if (handed == null || !handed.TryGetValue(name, out var given)) return false;
            gives.Add(given with { Name = name });
        }
        var press = new ServerBlockPress(panel.Number, panel.State, part, row, button, gives);
        if (!press.Fits || !gate.Take(began, Looks.Since(new(panel.Id, part, row, button)))) return false;
        panel.Source.Back(press);
        return true;
    }

    /// <summary>The player opened the window a place is in: the source that filled it hears it at most once in two seconds.</summary>
    public void Opened(string place)
    {
        if (Filling(place) is not { HeldOver: false, Source.IsOpen: true } panel) return;
        double now = clock();
        if (panel.Source.Opened.TryGetValue(place, out double last) && now - last < ServerBlockLimits.AskedEvery) return;
        panel.Source.Opened[place] = now;
        panel.Source.Back(new ServerBlockAsked(ServerBlockSight.Opened, panel.Number));
    }

    /// <summary>Whether the player sees a panel. The server hears only that, never why, and at most once in two seconds.</summary>
    public void Sight(HeldPanel panel, bool seen)
    {
        panel.Seen = seen;
        Tell(panel, clock());
    }

    void Tell(HeldPanel panel, double now)
    {
        bool seen = panel.Seen && Shows(panel);
        if (seen == panel.ToldSeen || panel.HeldOver || !panel.Source.IsOpen || now - panel.ToldAt < ServerBlockLimits.AskedEvery) return;
        (panel.ToldSeen, panel.ToldAt) = (seen, now);
        panel.Source.Back(new ServerBlockAsked(seen ? ServerBlockSight.Shown : ServerBlockSight.Hidden, panel.Number));
    }

    /// <summary>Once a frame.</summary>
    public void Tick()
    {
        if (!Any && !marksFresh) return;
        double now = clock();
        if (now >= heldUntil)
        {
            heldUntil = double.PositiveInfinity;
            DropPanels(p => p.HeldOver);
            DropMarks(m => m.HeldOver);
            DropWords(w => w.HeldOver);
        }
        foreach (var panel in panels)
        {
            Draw(panel, now);
            Tell(panel, now);
        }
        if (now >= markEnds) EndMarks(now);
        DrawMarks(now);
    }

    void EndMarks(double now)
    {
        DropMarks(m => now >= m.Ends);
        markEnds = double.PositiveInfinity;
        foreach (var m in marks.Values) markEnds = Math.Min(markEnds, m.Ends);
    }

    /// <summary>A packet, a body or an entry did not read.</summary>
    public void Refused(Exception ex) => trouble.Add(ex.Message.Replace("a server window with ", "", StringComparison.Ordinal));

    /// <summary>What did not read since the last time, for the log: a line a second at most, however much a server sends.</summary>
    public string TakeTrouble() => trouble.Take();
}
