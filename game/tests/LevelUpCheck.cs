using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json.Nodes;
using Godot;
using Maple2.PacketLib.Tools;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Replay;
using Ms2.Net.Wire;
using Ms2.Ui;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>
/// What the frames of a level up cost (res://tests/level_up.tscn; headless it measures the main thread alone). Opens the field with its HUD
/// (the same --field) under a live session whose connection is up on no socket, and once the field stands and the effects are read ahead
/// gives it what a server sends at a level up, in its order: the experience, the level, the skill book, the stat block, the quick slots and two
/// trophies. The character has what an old one has: --bag items (default 540), every trophy of the table,
/// --quests running quests (default 12), full quick slots and bound keys; 0 leaves the bag, the trophies or the quests out.
/// --from (default 10,40,75): the levels it starts from, --times (default 11) level ups from each. Every second one brings skills that were not
/// learnt (on the global tables the level itself also teaches). Then another player's level ups (--others, default 11) and the
/// own adventure level's (--adventure, default 11). --every seconds (default 4) from one to the next; the last second of each is
/// the quiet HUD beside it. Prints for each part the frames' length and the main and the render thread's time on a core and the bytes the main thread
/// allocated (ms: average, median, mean of the worst 1 %, worst), and each level up's longest frame. --out FILE keeps a line a frame (from: the frame's start on the machine's steady clock).
/// --jit FILE names the methods the runtime compiled on the main thread in each frame of a level up (its listener costs time: not for a measured run).
/// --gate FILE is the perf gate's level_up session (tools/perfgate/run.sh): fewer level ups, all at a fixed frame, and FILE gets the counts of each
/// (bytes, compiled methods, files the main thread read itself), which the gate holds to its limits.
/// By itself no check of a limit: quits with 0 once everything was measured, 2 when it could not be or a packet's handling threw.
/// </summary>
public partial class LevelUpCheck : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int Self = 1, Other = 2;
    const long Character = 11;
    const double Quiet = 1;    // seconds at the end of each level up that count as the quiet HUD
    const double Lead = 0.5;   // seconds before each level up, not measured: the skill book of before it

    sealed record Case(string Kind, int From, int Time, bool Skills);
    readonly record struct Row(int Case, int Frame, bool Quiet, double Wall, double Main, double Render, double Gpu, long Bytes, int Collections, long From);

    /// <summary>The first callback of a frame: the frame before it ends here, and the packets of this one arrive.</summary>
    sealed partial class First : Node
    {
        public LevelUpCheck Check;
        public override void _Process(double delta) => Check.Step();
    }

    /// <summary>The methods the runtime compiled on the main thread, each with its time on the steady clock.</summary>
    sealed class JitNames(int thread) : EventListener
    {
        readonly List<(long At, string Method)> got = new();
        readonly DateTime day = DateTime.UtcNow;
        readonly long clock = Stopwatch.GetTimestamp();

        protected override void OnEventSourceCreated(EventSource source)
        {
            if (source.Name == "Microsoft-Windows-DotNETRuntime") EnableEvents(source, EventLevel.Verbose, (EventKeywords)0x10);
        }

        protected override void OnEventWritten(EventWrittenEventArgs e)
        {
            if (e.OSThreadId != thread || e.EventName?.StartsWith("MethodJittingStarted", StringComparison.Ordinal) != true) return;
            string Part(string name) => e.PayloadNames!.IndexOf(name) is >= 0 and var i ? e.Payload![i]?.ToString() : "";
            lock (got) got.Add((clock + (long)((e.TimeStamp.ToUniversalTime() - day).TotalSeconds * Stopwatch.Frequency), $"{Part("MethodNamespace")}::{Part("MethodName")} {Part("MethodSignature")}"));
        }

        public (long At, string Method)[] Take() { lock (got) return got.ToArray(); }
    }

    readonly List<Case> cases = new();
    readonly List<Row> rows = new(1 << 17);
    string outFile, jitFile, gateFile;
    JitNames jit;
    int[] froms = { 10, 40, 75 };
    int times = 11, others = 11, adventure = 11, jobGroup = 70, map = 2000001;
    double wait = 15, every = 4;
    int bag = 540, trophies = 1, quests = 12;
    readonly List<(int Slot, QuickSlotEntry Entry)>[] pages = { new(), new(), new() };
    int[] trophyIds = Array.Empty<int>();
    long count = 1;
    bool gpu, lead;
    LiveSession session;
    TcpTransport game;
    ProtocolProfile profile;
    Field field;
    SkillBook learnt, unlearnt;
    Rid view;
    int frames, unread, current = -1, at, adventureLevel = 1;
    long caseFrom, frameAt, cpu, render, bytes;
    int collections;
    FileStream sched, renderSched;
    readonly byte[] text = new byte[96];

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
        {
            string v = args[i + 1];
            int Int() => int.Parse(v, CultureInfo.InvariantCulture);
            switch (args[i])
            {
                case "--out": outFile = v; break;
                case "--gate": gateFile = v; froms = new[] { 40 }; times = 7; others = adventure = 3; break;
                case "--from": froms = v.Split(',').Select(static n => int.Parse(n, CultureInfo.InvariantCulture)).ToArray(); break;
                case "--times": times = Int(); break;
                case "--others": others = Int(); break;
                case "--adventure": adventure = Int(); break;
                case "--bag": bag = Int(); break;
                case "--trophies": trophies = Int(); break;
                case "--quests": quests = Int(); break;
                case "--job": jobGroup = Int(); break;
                case "--map": map = Int(); break;
                case "--gpu-time": gpu = v == "1"; break;
                case "--every": every = double.Parse(v, CultureInfo.InvariantCulture); break;
                case "--jit": jitFile = v; jit = new JitNames(System.Environment.ProcessId); break;
                case "--wait": wait = double.Parse(v, CultureInfo.InvariantCulture); break;
            }
        }
        foreach (int from in froms) for (int n = 0; n < times; n++) cases.Add(new Case("own", from, n, n % 2 == 1));
        for (int n = 0; n < others; n++) cases.Add(new Case("other", 40, n, false));
        for (int n = 0; n < adventure; n++) cases.Add(new Case("adventure", 1, n, false));
        ThreadCost.FindRenderThread();
        CallDeferred(MethodName.Move);
    }

    static void Set(object o, string name, object value) => o.GetType().GetField(name, Private)!.SetValue(o, value);

    void Move()
    {
        var root = GetTree().Root;
        GetParent().RemoveChild(this);
        root.AddChild(this);
        root.MoveChild(this, 0);
        AddChild(new First { Check = this, ProcessPriority = int.MinValue }, false, InternalMode.Front);
        Connect(root);
        GetTree().ChangeSceneToFile("res://ui/hud.tscn");
    }

    /// <summary>The live session of a character that is in the field, as after the entry.</summary>
    void Connect(Node root)
    {
        profile = Settings.DataDir.Contains("GMS2", StringComparison.OrdinalIgnoreCase) ? ProtocolProfile.Gms2 : ProtocolProfile.Kms2525;
        game = new TcpTransport(false);
        var channel = new MapleChannel(Stream.Null) { Profile = profile };
        var (encrypt, decrypt) = new Handshake { Version = profile.Version, ServerRecvIv = 1, BlockIv = 23 }.CreateCiphers();
        channel.SetCiphers(encrypt, decrypt);   // what the client sends goes out, to nowhere
        Set(game, "session", new ClientSession(channel));
        Set(game, "connected", true);
        session = new LiveSession { Name = "LiveSession", ProcessMode = ProcessModeEnum.Always };
        Set(session, "game", game);
        Set(session, "selfObject", Self);
        var enter = new ServerEnter { ObjectId = Self, CharacterId = Character, Channel = 1, Wallet = new long[14], UnlockedMaps = Array.Empty<int>(), UnlockedTaxis = Array.Empty<int>() };
        Set(session, "entry", new GameEntry(enter, null, new RequestFieldEnter(0, map, 0, 0, 0, 0, default, default, 0)));
        session.Me.ObjectId = Self;
        session.Me.User = new UserBlock { CharacterId = Character, Name = "Hero", Level = (short)froms.DefaultIfEmpty(40).First(), JobCode = jobGroup, Job = jobGroup * 10 };
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        root.AddChild(session);
        var built = typeof(LiveSession).GetMethod("OnFieldBuilt", Private)!;
        Field.Built += (Action<Field, ModelBuilder>)Delegate.CreateDelegate(typeof(Action<Field, ModelBuilder>), session, built);
        Set(session, "bindPending", true);
    }

    void Step()
    {
        frames++;
        if (field == null)
        {
            if (Field.LoadComplete && Under<Field>(GetTree().Root) is { } f && session.OwnPlayer != null) Begin(f);
            else if (frames > 60 * 600) Fail("the field did not load or the player was not bound");
            return;
        }
        if (gateFile != null) { GateStep(); return; }
        long now = Stopwatch.GetTimestamp(), wasCpu = cpu, wasRender = render, wasBytes = bytes;
        int wasCollections = collections;
        cpu = OnCore(sched); render = OnCore(renderSched);
        bytes = GC.GetAllocatedBytesForCurrentThread(); collections = GC.CollectionCount(0);
        if (wait > 0)
        {
            if (EffectPreload.Queued == 0) wait -= Stopwatch.GetElapsedTime(frameAt, now).TotalSeconds;   // read ahead first
            else if (++unread > 60 * 600) { Fail($"{EffectPreload.Queued} effects are still not read ahead"); return; }
            frameAt = now;
            if (wait <= 0) Next(now);
            return;
        }
        double since = Stopwatch.GetElapsedTime(caseFrom, now).TotalSeconds;
        if (lead) { frameAt = now; if (since >= Lead) Start(now); return; }
        rows.Add(new Row(current, at, since > every - Quiet, Stopwatch.GetElapsedTime(frameAt, now).TotalMilliseconds, (cpu - wasCpu) / 1e6, (render - wasRender) / 1e6,
            gpu ? RenderingServer.ViewportGetMeasuredRenderTimeGpu(view) : 0, bytes - wasBytes, collections - wasCollections, frameAt));
        frameAt = now; at++;
        if (since >= every) Next(now);
    }

    const int GateSettle = 600;   // frames after the last effect is read ahead
    const int GateLead = 45;      // frames from the book of before a level up to the level up, a full collection between them
    const int GateFrames = 120;   // measured frames of each level up
    readonly JsonArray gateRows = new();
    Counts gateFrom;
    int gateClock;               // frames since the settle began
    long gateFrame, gateMost, gateLongest;

    /// <summary>What the main thread has done so far.</summary>
    readonly record struct Counts(long Bytes, long Methods, int Gc0, int Nodes, int AtlasReads, int Decodes, int Parses, int Pictures)
    {
        public static Counts Now() => new(GC.GetAllocatedBytesForCurrentThread(), System.Runtime.JitInfo.GetCompiledMethodCount(true), GC.CollectionCount(0),
            (int)Performance.GetMonitor(Performance.Monitor.ObjectNodeCount), Ui.UiAssets.AtlasMainUnnamed, ModelBuilder.MainDecodes,
            Ms2.Formats.Cache.CacheStore.FirstUseBuilds, Ui.Native.NativePictures.InFrame.Count);
    }

    /// <summary>The gate's session: the same level ups by the count of the frames, not by the clock, so every run does the same work in the same frame.</summary>
    void GateStep()
    {
        at++;
        if (wait <= 0 || EffectPreload.Queued == 0) Ui.HudScene.GateClockTo(++gateClock);   // the HUD's and the field's timers run by the frames too
        if (wait > 0)
        {
            if (EffectPreload.Queued > 0 && at < 60 * 600) { unread = at; return; }
            if (at - unread < GateSettle) return;
            wait = at = 0;
            Next(0);
            return;
        }
        if (lead)
        {
            if (at == GateLead / 2) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }
            if (at < GateLead) return;
            gateFrom = Counts.Now();
            gateFrame = gateFrom.Bytes; gateMost = gateLongest = 0;
            frameAt = Stopwatch.GetTimestamp();
            Start(0);
            return;
        }
        long now = Stopwatch.GetTimestamp(), bytesNow = GC.GetAllocatedBytesForCurrentThread();
        gateMost = Math.Max(gateMost, bytesNow - gateFrame);
        gateLongest = Math.Max(gateLongest, now - frameAt);
        frameAt = now; gateFrame = bytesNow;
        if (at < GateFrames) return;
        var to = Counts.Now();
        var c = cases[current];
        string kind = c.Skills ? "skills" : c.Kind;
        int before = gateRows.Count(r => (string)r!["kind"] == kind);
        gateRows.Add(new JsonObject
        {
            ["kind"] = kind, ["time"] = before == 0 ? "first" : "repeat",
            ["main_bytes"] = to.Bytes - gateFrom.Bytes, ["frame_bytes"] = gateMost, ["jit_methods"] = to.Methods - gateFrom.Methods,
            ["gc0"] = to.Gc0 - gateFrom.Gc0, ["nodes"] = to.Nodes - gateFrom.Nodes, ["atlas_main_unnamed"] = to.AtlasReads - gateFrom.AtlasReads,
            ["texture_main_decodes"] = to.Decodes - gateFrom.Decodes, ["cache_parses"] = to.Parses - gateFrom.Parses, ["pictures_unasked"] = to.Pictures - gateFrom.Pictures,
            ["frame_worst_ms"] = Math.Round(gateLongest * 1000.0 / Stopwatch.Frequency, 3),
        });
        at = 0;
        Next(0);
    }

    /// <summary>The session's file; an own level up that changed nothing would be a good number, so the scene's own checks come first (Say).</summary>
    void GateWrite()
    {
        foreach (var r in gateRows) GD.Print("level up: " + r!.ToJsonString());
        File.WriteAllText(gateFile, new JsonObject
        {
            ["case"] = "level_up",
            ["inputs"] = TestHooks.Env(Hook.PERF_GATE_INPUTS) is { Length: > 0 } inputs ? JsonNode.Parse(inputs) : null,
            ["level_ups"] = gateRows,
        }.ToJsonString());
    }

    void Next(long now)
    {
        if (++current == cases.Count) { Say(); return; }
        lead = true;
        caseFrom = now;
        StallRecorder.Step = "before";
        // the book of before the level up
        if (cases[current].Kind == "own") Send(Inbound.Job, w => Book(w, Self, cases[current].Skills ? unlearnt : learnt));
    }

    void Start(long now)
    {
        lead = false;
        caseFrom = now; at = 0;
        var c = cases[current];
        StallRecorder.Step = $"{c.Kind} {c.From} {c.Time}";
        switch (c.Kind)
        {
            case "own": LevelUp(Self, c.From + c.Time + 1); break;
            case "other": LevelUp(Other, c.From + c.Time + 1); break;
            case "adventure": Send(Inbound.Prestige, w => { w.WriteByte(2); w.WriteInt(Self); w.WriteInt(++adventureLevel); }); break;
        }
    }

    void Begin(Field f)
    {
        field = f;
        static FileStream Of(int tid) => new($"/proc/self/task/{tid}/schedstat", FileMode.Open, System.IO.FileAccess.Read, FileShare.ReadWrite, 1);
        if (OperatingSystem.IsLinux())
        {
            sched = Of(OS.GetProcessId());
            if (ThreadCost.RenderTid != 0) renderSched = Of(ThreadCost.RenderTid);
        }
        view = GetTree().Root.GetViewportRid();
        if (gpu) RenderingServer.ViewportSetMeasureRenderTime(view, true);
        learnt = UiFixture.NewCharacterSkillBook(Ms2.Ui.Skills.JobTable.Load(f.Packs), jobGroup);
        // the same book with the skills a level up teaches not learnt yet
        unlearnt = new SkillBook { Rank = learnt.Rank, JobGroup = learnt.JobGroup, Skills = learnt.Skills.Select(static s => s with { Learned = false }).ToList() };
        Own(f);
        Send(Inbound.Job, w => Book(w, Self, learnt));   // a character enters with its book: its skills' effects are read ahead before the first level up, not in it
        if (others > 0)
        {
            var u = new FieldAddUser
            {
                ObjectId = Other, Position = session.OwnPlayer is { } p ? new(p.GlobalPosition.X + 150, -p.GlobalPosition.Z, p.GlobalPosition.Y) : default,
                Skin = new SkinColor(new Rgba(190, 215, 250, 255), new Rgba(150, 180, 230, 255)),
                User = new UserBlock { Name = "Friend", CharacterId = Character + 1, Job = jobGroup * 10, JobCode = jobGroup, Level = 40, GuildName = "", Motto = "", Picture = "" },
            };
            for (int k = 0; k < 3; k++) u.Stats[k] = (1000, 100, 100, 100, 100);
            Under<RemoteLayer>(GetTree().Root)?.Tracker.AddUser(new UserAddedEvent(0, u, false));
        }
        if (gateFile != null)
        {
            if (Ui.HudScene.GateTickMs == null) { Fail("--gate needs MS2_PERF_GATE_CASE=level_up: the timers run by the real clock without it"); return; }
            // what runs by the clock would give each run other counts: held, as the gate's other sessions hold it (HudScene.GateStep)
            Ms2.Formats.World.EffectRandom.Tick = 1;
            GD.Seed(1);                                                     // the effects' particles
            if (session.OwnPlayer is { } me) me.IdleRandom = static _ => 0;   // the own player's idle gestures
            AheadTask.WaitForWorker = true;
            FieldAudio.Instance?.GateHoldMusic();
            FieldAudio.Instance?.GateHold3d();
            var pregrow = typeof(Ui.HudScene).GetMethod("GatePregrowTrackers", Private | BindingFlags.Static)!;
            if (!(bool)pregrow.Invoke(null, new object[] { 60_000 })!) { Fail("the DisposablesTracker pre-grow failed"); return; }
        }
        frameAt = Stopwatch.GetTimestamp();
        GD.Print($"level up: the field stands after {frames} frames, {learnt.Skills.Count} skills in the book, {cases.Count} level ups");
    }

    /// <summary>What an old character owns: a bag of gear of every level, potions and the rest, the trophies, running quests, full quick slots.</summary>
    void Own(Field f)
    {
        var table = LiveSession.ItemTable();
        long uid = 1000;
        var potions = new List<EquipItem>();
        if (bag > 0 && table != null)
        {
            var all = table.Ids().Order().Select(table.Get).Where(static d => d is { StandIn: false }).ToArray();
            void Load(int tab, int n, Func<Ms2.Ui.Items.ItemData, bool> which, List<EquipItem> into = null)
            {
                var of = all.Where(which).ToArray();
                n = Math.Min(n, of.Length);
                var items = Enumerable.Range(0, n).Select(i => new EquipItem { Id = of[(long)i * of.Length / n].Id, Uid = ++uid, InventorySlot = (short)i, Amount = 1 + i % 7, Rarity = 1 + i % 4 }).ToList();
                session.Items.Apply(new ItemMessage.ExpandCount(tab, n));
                session.Items.Apply(new ItemMessage.LoadTab(tab, items));
                into?.AddRange(items);
            }
            Load(0, bag / 2, static d => d.IsEquip && d.LevelLimit > 1);
            Load(3, bag / 4, static d => d.IsConsumable, potions);
            Load(7, bag - bag / 2 - bag / 4, static d => d.Type is 4 or 6);
        }
        for (int i = 0; i < Slots; i++)
            for (int page = 0; page < pages.Length; page++)
                pages[page].Add((i, i < 14 && i < learnt.Skills.Count ? new QuickSlotEntry(learnt.Skills[(i + page * 7) % learnt.Skills.Count].SkillId, 0, 0)
                    : i - 14 < potions.Count && i >= 14 ? new QuickSlotEntry(0, potions[i - 14].Id, potions[i - 14].Uid) : new QuickSlotEntry(0, 0, 0)));
        if (trophies > 0)
        {
            var have = AchieveData.LoadAll(f.Packs).Values.Where(static a => a.GradeConditions.Count > 0).OrderBy(static a => a.Id).ToArray();
            session.Achieves.Apply(new AchieveMessage.Rows(have.Select(static (a, i) =>
                (a.Id, a.FirstGrade, new AchieveProgress((byte)(i % 3 == 0 ? 3 : 2), 0, a.FirstGrade, a.FirstGrade, false, 1, new Dictionary<int, long>()))).ToList()));
            trophyIds = have.Where(static (_, i) => i % 3 != 0).Select(static a => a.Id).Take(2).ToArray();
        }
        if (quests > 0)
        {
            var running = Quests()?.Quests.Where(static q => q.Type is 0 or 1).Take(quests).Select(static q => (int)q.Id).ToArray() ?? Array.Empty<int>();
            session.Quests.Apply(new QuestMessage.Load(running.Select(static id => new QuestRecord { Id = id, State = (int)QuestStateValue.Started, StartTime = 1, Progress = new long[1] }).ToList()));
        }
        GD.Print($"level up: {session.Items.All.Count()} items in the bag, {session.Achieves.Sum} trophies done, {session.Quests.All.Count} quests");
    }

    /// <summary>The quest table of the HUD's quest log, read when it is first asked for.</summary>
    Ms2.Quest.QuestTable Quests()
    {
        var hud = Under<Ui.HudScene>(GetTree().Root);
        typeof(Ui.HudScene).GetMethod("QuestLogSource", Private)!.Invoke(hud, null);
        return (Ms2.Quest.QuestTable)typeof(Ui.HudScene).GetField("questTable", Private)!.GetValue(hud);
    }

    void LevelUp(int id, int level)
    {
        bool own = id == Self;
        if (own)
            Send(Inbound.ExpUp, w => { w.WriteByte(0); w.WriteLong(500); w.Write<ushort>(1); w.WriteLong(10); w.WriteLong(0); w.WriteInt(0); w.WriteBool(false); });
        Send(Inbound.LevelUp, w => { w.WriteInt(id); w.Write<ushort>((ushort)level); });
        Send(Inbound.Job, w => Book(w, id, learnt));
        if (!own) return;
        Send(Inbound.Stat, w =>
        {
            w.WriteInt(id); w.WriteByte(0); w.WriteByte(PlayerStat.Total);
            for (int a = 0; a < PlayerStat.Total; a++)
                for (int k = 0; k < 3; k++)
                    if (a == PlayerStat.Health) w.WriteLong(1000 + level * 50); else w.WriteInt(100 + level);
        });
        Send(Inbound.KeyTable, w => w.WriteBytes(ServerKeyTable.Write(7, false, null, 0, pages)));
        count++;
        foreach (int trophy in trophyIds)
            Send(Inbound.Achieve, w => { w.WriteByte(2); w.WriteInt(trophy); w.WriteByte(2); w.WriteInt(0); w.WriteInt(1); w.WriteInt(1); w.WriteBool(false); w.WriteLong(count); w.WriteInt(1); w.WriteInt(1); w.WriteLong(count); });
    }

    const int Slots = 25;

    void Book(ByteWriter w, int id, SkillBook book)
    {
        if (!profile.IsGms2) { w.WriteBytes(JobPacket.Write(id, 1, book)); return; }
        w.WriteInt(id); w.WriteByte(1);
        w.WriteInt(jobGroup * 10); w.WriteByte(1); w.WriteInt(jobGroup);
        for (int list = 0; list < 4; list++)
        {
            var part = list == 0 ? book.Skills : Array.Empty<BookSkill>();
            w.WriteByte((byte)part.Count);
            foreach (var s in part) { w.WriteBool(false); w.WriteBool(s.Learned); w.WriteInt(s.SkillId); w.WriteInt(s.Level); w.WriteBool(false); }
        }
    }

    readonly Dictionary<Inbound, ushort> codes = new();

    void Send(Inbound op, Action<ByteWriter> body)
    {
        if (!codes.TryGetValue(op, out ushort code))
            codes[op] = code = (ushort)Enumerable.Range(0, ushort.MaxValue).First(i => profile.Is((ushort)i, op));
        var w = new ByteWriter();
        body(w);
        game.Incoming.Enqueue(new RawPacket(code, w.Buffer.AsSpan(0, w.Length).ToArray()));
    }

    long OnCore(FileStream of)
    {
        if (of == null) return 0;
        of.Position = 0;
        int n = of.Read(text, 0, text.Length);
        long v = 0;
        for (int i = 0; i < n && text[i] is >= (byte)'0' and <= (byte)'9'; i++) v = v * 10 + (text[i] - '0');
        return v;
    }

    static string Of(IEnumerable<double> values)
    {
        var v = values.Order().ToArray();
        int worst = Math.Max(1, v.Length / 100);
        return $"{v.Average(),6:0.00} {v[v.Length / 2],6:0.00} {v[^worst..].Average(),6:0.00} {v[^1],6:0.00}";
    }

    void Say()
    {
        StallRecorder.Step = "end";
        GD.Print("level up: ms: average, median, worst 1 %, worst");
        foreach (var g in rows.GroupBy(r => r.Quiet ? "quiet" : cases[r.Case] is { } c && c.Time == 0 ? $"{c.Kind} {c.From} first" : $"{cases[r.Case].Kind} {cases[r.Case].From}{(cases[r.Case].Skills ? " skills" : "")}"))
            GD.Print($"level up: {g.Key,-16} {g.Count(),6} frames | wall {Of(g.Select(static r => r.Wall))} | main {Of(g.Select(static r => r.Main))} | render {Of(g.Select(static r => r.Render))} | gpu {Of(g.Select(static r => r.Gpu))} | {g.Sum(static r => r.Collections)} gcs");
        foreach (var g in rows.Where(static r => !r.Quiet).GroupBy(static r => r.Case))
        {
            var c = cases[g.Key];
            var long3 = g.OrderByDescending(static r => r.Main).Take(4);
            GD.Print($"level up: {c.Kind} {c.From}+{c.Time + 1}{(c.Skills ? " skills" : "")}: {g.Sum(static r => r.Bytes) / 1024.0:0} KB, longest "
                + string.Join(", ", long3.Select(static r => $"frame {r.Frame} main {r.Main:0.0} render {r.Render:0.0} wall {r.Wall:0.0} ({r.Bytes / 1024.0:0} KB)")));
        }
        if (outFile != null)
            File.WriteAllLines(outFile, rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{cases[r.Case].Kind}\t{cases[r.Case].From}\t{cases[r.Case].Time}\t{(cases[r.Case].Skills ? 1 : 0)}\t{(r.Quiet ? 1 : 0)}\t{r.Frame}\t{r.Wall:0.000}\t{r.Main:0.000}\t{r.Render:0.000}\t{r.Gpu:0.000}\t{r.Bytes}\t{r.Collections}\t{r.From}"))
                .Prepend("kind\tlevel\ttime\tskills\tquiet\tframe\twall\tmain\trender\tgpu\tbytes\tgcs\tfrom"));
        if (jit != null)
            File.WriteAllLines(jitFile, jit.Take().Select(j => (j.Method, Row: rows.FindLast(r => r.From <= j.At))).Where(static j => j.Row.From != 0 && !j.Row.Quiet)
                .Select(j => $"{cases[j.Row.Case].Kind}\t{cases[j.Row.Case].From}\t{cases[j.Row.Case].Time}\t{j.Row.Frame}\t{j.Method}"));
        int want = froms.Length == 0 || times == 0 ? session.Me.User.Level : froms[^1] + times;
        if (session.PacketFaults > 0) Fail($"{session.PacketFaults} packets threw: {session.LastPacketFault}");
        else if (session.Me.User.Level != want) Fail($"the own level is {session.Me.User.Level}, want {want}");
        else { if (gateFile != null) GateWrite(); End(0); }
    }

    void Fail(string why) { GD.Print("level up: FAIL " + why); End(2); }

    void End(int code)
    {
        foreach (var c in GetChildren(true)) c.SetProcess(false);
        Set(session, "game", null);
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
        game.Dispose();
        GetTree().Quit(code);
    }

    static T Under<T>(Node n) where T : Node
    {
        foreach (var c in n.GetChildren()) if ((c as T ?? Under<T>(c)) is { } found) return found;
        return null;
    }
}
