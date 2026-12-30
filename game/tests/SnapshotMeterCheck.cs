using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net;
using Ms2.Net.Extended;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Extended;
using Ms2.Ui.Hud;
using Ms2Godot.Net;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Scene check (res://tests/snapshot_meter.tscn): the two damage meters in the HUD, fed through the session's own packet handler. On a stock
/// server's connection the extended server's packet changes nothing, nothing is sent, and the meters show the client's own records; on an
/// extended server's one they show its count, a member opens the breakdown, and what is asked for is asked once. Args after `--`: --phone
/// (the pages for fingers). With MS2_SHOTS=dir it saves a picture per step. Quits with 0 when all hold, else 1.
/// </summary>
public partial class SnapshotMeterCheck : Node
{
    public override void _Ready() => GetTree().Root.CallDeferred(Node.MethodName.AddChild, new SnapshotMeterDriver());
}

/// <summary>Driver at tree root so it outlives the ChangeSceneToFile into res://ui/hud.tscn.</summary>
public partial class SnapshotMeterDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly ulong startMs = Time.GetTicksMsec();
    readonly List<string> fails = new();
    readonly List<IOutPacket> sent = new();
    static readonly string shots = System.Environment.GetEnvironmentVariable("MS2_SHOTS");
    LiveSession session;
    HudScene hud;
    TcpTransport game;
    PartyBook party;
    long self;
    int wait;
    bool started;

    void Is(bool ok, string what) { GD.Print($"snapshot meter: {(ok ? "ok" : "FAIL")} - {what}"); if (!ok) fails.Add(what); }
    static object Get(object o, string name) => o.GetType().GetField(name, Private)!.GetValue(o);
    object Call(string name, params object[] args) => typeof(HudScene).GetMethod(name, Private)!.Invoke(hud, args);
    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    public override void _Ready()
    {
        Settings.OriginalInventory = false;
        Settings.TouchWindows = OS.GetCmdlineUserArgs().Contains("--phone") ? TouchOptions.Mode.On : TouchOptions.Mode.Off;
        session = new LiveSession();
        typeof(LiveSession).GetField("selfObject", Private)!.SetValue(session, 1);
        session.Me.User = new UserBlock { Name = "Hero", Level = 60, JobCode = 10, Job = 100 };
        typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }

    void Finish()
    {
        SetProcess(false);
        if (session != null)
        {
            Connect(null);
            typeof(LiveSession).GetProperty("Instance")!.SetValue(null, null);
            session.Free();
            session = null;
        }
        GD.Print(fails.Count == 0 ? "snapshot meter: OK" : $"snapshot meter: {fails.Count} FAILED: {string.Join("; ", fails)}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 240_000) { fails.Add("timed out"); Finish(); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete || ++wait < 30) return;
        hud = h; started = true;
        _ = Guarded();
    }

    async Task Guarded()
    {
        try { await Run(); }
        catch (Exception e) { fails.Add("threw " + e); }
        if (session != null) Finish();
    }

    void Connect(ProtocolProfile profile)
    {
        var field = typeof(LiveSession).GetField("game", Private)!;
        field.SetValue(session, null);
        game?.Dispose();
        game = null;
        if (profile == null) return;
        game = new TcpTransport(false);
        typeof(TcpTransport).GetField("session", Private)!.SetValue(game, new ClientSession(new MapleChannel(Stream.Null) { Profile = profile }));
        field.SetValue(session, game);
    }

    void Receive(byte[] body) =>
        typeof(LiveSession).GetMethod("Handle", Private, new[] { typeof(RawPacket) })!.Invoke(session, new object[] { new RawPacket(MeterSnapshot.Op, body) });

    PartyDpsController Party => (PartyDpsController)Get(hud, "partyDps");
    IndividualDpsController Solo => (IndividualDpsController)Get(hud, "individualDps");
    DamageCountDialogController Window => (DamageCountDialogController)Get(hud, "damageCount");
    bool Shown => Get(hud, "damageCountMovie") != null && Window is { IsClosed: false };

    async Task Shot(string name)
    {
        await Frames(40);
        if (string.IsNullOrEmpty(shots) || DisplayServer.GetName() == "headless") return;
        Directory.CreateDirectory(shots);
        GetViewport().GetTexture().GetImage().SavePng(Path.Combine(shots, name + ".png"));
    }

    async Task Escape()
    {
        foreach (bool down in new[] { true, false })
            hud.GetViewport().PushInput(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = down }, true);
        await Frames(90);
    }

    string Told() => string.Join(", ", sent.Select(static p => p.ToString()));

    async Task Run()
    {
        bool data = ExtendedData.Has(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), ExtendedFeature.SnapshotMeter);
        GD.Print($"snapshot meter: the data {(data ? "has" : "has no")} texts of that server");
        self = 8;
        var enter = new ServerEnter { ObjectId = 1, CharacterId = self, Channel = 1, Wallet = new long[14], UnlockedMaps = [], UnlockedTaxis = [] };
        typeof(LiveSession).GetField("entry", Private)!.SetValue(session, new GameEntry(enter, null, new RequestFieldEnter(0, 2000001, 0, 0, 0, 0, default, default, 0)));
        party = session.Party;
        var user = new PartyUser { CharacterId = self, Name = "Hero", Level = 60, Job = 100 };
        party.Apply(new PartyInfo(false, 7, self, [new(false, user), .. Enumerable.Range(11, 3).Select(static i => new PartyInfoMember(false,
            new PartyUser { CharacterId = i, Name = "Member " + i, Level = (short)(50 + i), Job = 100 * (i - 9) }))], false, 0), self, true);
        long[] ids = [.. party.Members.Select(static m => m.CharacterId)];
        var book = session.Extended.SnapshotMeter;
        book.Send = sent.Add;

        foreach (var profile in new[] { ProtocolProfile.Kms2525, ProtocolProfile.Gms2 })
        {
            Connect(profile);
            Open();
            Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Party, ids));
            Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Solo, [self]));
            await Frames(200);
            Is(Party is { IsClosed: false, Elsewhere: null } && Solo is { IsClosed: false, Elsewhere: null }, $"{profile.Name}: both meters are the client's own");
            Is(!book.Has(MeterDialog.Party) && !book.Has(MeterDialog.Solo), $"{profile.Name}: 0xE010 is no packet of it");
            Call("OpenDamageCount", MeterDialog.Party, self);
            await Frames(5);
            Is(!Shown, $"{profile.Name}: there is no breakdown");
            Is(sent.Count == 0, $"{profile.Name}: nothing is sent ({Told()})");
            await Shot("0-" + profile.Name);
            Close();
            await Frames(60);
        }

        Connect(ProtocolProfile.Gms2Extended);
        Open();
        await Frames(10);
        if (!data)
        {
            Is(Party.Elsewhere == null && Solo.Elsewhere == null && sent.Count == 0, "without the data the meters stay as they are");
            Finish();
            return;
        }
        Is(sent.SequenceEqual([new MeterRequest(MeterRequest.Open, MeterDialog.Party), new MeterRequest(MeterRequest.Open, MeterDialog.Solo)]), $"each meter is opened once ({Told()})");
        Is(!book.Counts(MeterDialog.Party), "until the server speaks the client's own records are shown");
        sent.Clear();
        Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Party, ids));
        Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Solo, [self]));
        await Shot("1-meters");
        Is(book.Counts(MeterDialog.Party) && Party.Elsewhere != null && sent.Count == 0, "the snapshots are shown, and nothing is asked for");
        Receive([1, 2, 3]);
        Receive([0, 9]);
        await Frames(5);
        Is(book.Of(MeterDialog.Party).Count == ids.Length, "a short or an unknown packet changes nothing");

        await TheBreakdown(book, ids);

        Close();
        await Frames(10);
        sent.Clear();
        GetTree().UnloadCurrentScene();
        await Frames(10);
        Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Party, ids, 9));
        await Frames(5);
        Is(sent.Count == 0, $"a snapshot on its way when the meter closed is not answered ({Told()})");
        Finish();
    }

    void Open()
    {
        if (GameOptions.Current.InterfaceOption is { } o) (o.EnableIndividualDamageMeter, o.IndividualDamageMeterAllowed) = (true, true);
        Call("OpenPartyDps");
        Call("OpenIndividualDps");
    }

    void Close()
    {
        if (Party is { IsClosed: false } p) p.CloseKeepingTheGroup();
        if (Solo is { IsClosed: false } s) s.CloseFromOptions();
    }

    async Task TheBreakdown(SnapshotMeterBook book, long[] ids)
    {
        Call("OpenDamageCount", MeterDialog.Party, ids[1]);
        for (int i = 0; i < 300 && !Shown; i++) await Frames(1);
        await Frames(5);
        var q = new MeterQuestion(MeterDialog.Party, ids[1], false, MeterTopic.Damage);
        Is(Shown && sent.SequenceEqual([new MeterBreakdownRequest(q)]), $"a member's breakdown is asked for once ({Told()})");
        if (!Shown) return;
        Is(Window.Native != null, "in a window of our own");
        await Shot("2-waiting");
        var tables = Window.Model.Tables;
        (MeterSource, int)[] entries = [.. SnapshotMeterFixture.Skills(tables, 9).Select(static id => (MeterSource.Skill, id)), (MeterSource.KillHeal, 0)];
        Receive(SnapshotMeterFixture.Answer(q, 95_000, 42_000_000, entries));
        await Shot("3-lines");
        Is(!book.Waits && Window.Native.Lines.Count > entries.Length, "the answer fills it");
        sent.Clear();
        Receive(SnapshotMeterFixture.Snapshot(MeterDialog.Party, ids, 5));
        await Frames(5);
        Is(sent.All(p => p is MeterBreakdownRequest r && r.Question == q) && sent.Count <= 1, $"the fight goes on: asked again for the same only ({Told()})");
        Window.Native.PickPage(true);
        await Shot("4-columns");
        await Escape();
        Is(!Shown && Party is { IsClosed: false }, "Escape closes it and leaves the meter");
        await Frames(30);
        sent.Clear();
        await Frames(30);
        Is(sent.All(static p => p is MeterRequest { Command: MeterRequest.Open }), $"closed it asks for nothing ({Told()})");
    }
}
