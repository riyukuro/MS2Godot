using System.Collections.Generic;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/treasure_map_talk_end.tscn) of the treasure map dialog (UIItemTreasureMapDialog, 0x4f5b) opened by
/// a talk, in the HUD with a LiveSession that has no connection and the field's NpcTalk:
/// - the talk's open-dialog action (NpcTalk sub 4, uitalkcinematic.cpp:1222-1227) opens it, with the bag's map in its key list and
///   the "free" argument as the free flag;
/// - Esc on the dialog itself passes (vfunc_13 is 0; the talk window takes Esc while the talk runs);
/// - every end of the talk closes it: ResetTalk (uitalkcinematic.cpp:1507) runs CUIService::FUN_141adc2c0 (uiservice.cpp:1545-1563),
///   which closes 0x4f5b among the talk's dialogs. Checked for the player's end (Esc: NpcTalk 0 and ResetTalk, :1451) and for the
///   talk ending away from the dialog (the npc gone or out of range).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class TreasureMapTalkEndCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        var session = new Net.LiveSession();
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new TreasureMapTalkEndDriver(session));
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class TreasureMapTalkEndDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const long MapUid = 41;
    readonly Net.LiveSession session;
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    NpcTalk talk;
    FieldNpcs.Placed npc;
    int wait, overs;
    bool started;

    public TreasureMapTalkEndDriver(Net.LiveSession s) { session = s; }

    void Finish(bool ok, string what)
    {
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, null);
        if (!session.IsInsideTree()) session.Free();
        GD.Print("treasure map talk end: " + (ok ? "OK " : "FAIL ") + what);
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>The first item of the data whose function is TreasureMap (IsTreasureMap @0x140c57a70); 0 for none.</summary>
    static int MapItemId()
    {
        var packs = Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir);
        var perFile = new Regex(@"^itemdata/(\d+)\.xml$");
        foreach (var entry in packs.List("Xml"))
        {
            if (!perFile.IsMatch(entry)) continue;
            foreach (var e in Ms2.Formats.Text.PackXml.Parse(packs.Read("Xml", entry)).Root.Elements("item"))
                if (int.TryParse((string)e.Attribute("id"), out int id)
                    && Net.LiveSession.ItemDataOf(id)?.FunctionName == ItemTreasureMapDialogController.Function) return id;
        }
        return 0;
    }

    /// <summary>The talk's open-dialog action for the treasure map, as NpcTalk's OpenDialog raises it, and the queue's flush.</summary>
    async Task<(int State, bool Free, List<long> Maps, long Target, int Shown)?> OpenFromTalk(string argument)
    {
        session.RaiseTalkDialogOpen(ItemTreasureMapDialogController.Name, argument);
        session.TalkDialogs.OpenPending();          // no talk window in this check: its load is what flushes the queue
        for (int i = 0; i < 300 && hud.TreasureMapScripted() == null; i++) await Frames(1);
        await Frames(30);
        return hud.TreasureMapScripted();
    }

    async Task<bool> ClosedWithin(int frames)
    {
        for (int i = 0; i < frames; i++) { if (hud.TreasureMapScripted() == null) return true; await Frames(1); }
        return hud.TreasureMapScripted() == null;
    }

    async Task Run()
    {
        int mapId = MapItemId();       // the GMS2 data has none: the dialog opens with an empty key list and the closes are checked
        typeof(Net.LiveSession).GetProperty("Inventory")!.SetValue(session, new InventoryView(session.Items));
        session.Items.TabOf = _ => ItemTreasureMapDialogController.Category;
        session.Items.BaseSlots = _ => 48;
        session.Items.Apply(new ItemMessage.LoadTab(ItemTreasureMapDialogController.Category, mapId == 0 ? new EquipItem[0]
            : new[] { new EquipItem { Id = mapId, Uid = MapUid, InventorySlot = 0, Amount = 1, Rarity = 1 } }));
        bool Listed(List<long> maps) => mapId == 0 ? maps.Count == 0 : maps.Contains(MapUid);

        talk = new NpcTalk(Ms2.Formats.Pack.PackSet.Shared(Settings.DataDir), new List<FieldNpcs.Placed>(), null, null, session);
        AddChild(talk);
        npc = new FieldNpcs.Placed { Row = new NpcRow { Id = 11000327 }, Root = new Node3D(), ObjectId = 50000171 };
        session.TalkOver += () => overs++;

        // 1. the talk's open-dialog action opens it, the bag's map listed
        talk.LiveTalkingForCheck = npc;
        var tm = await OpenFromTalk("");
        if (tm is not { } t0) { Finish(false, "the talk's open-dialog action did not open the treasure map dialog"); return; }
        if (t0.Free || !Listed(t0.Maps)) { Finish(false, $"the key list [{string.Join(",", t0.Maps)}] lacks the bag's map {MapUid} (free {t0.Free})"); return; }
        var treasureMap = (ItemTreasureMapDialogController)typeof(HudScene).GetField("treasureMap", Private)!.GetValue(hud);

        // 2. Esc on the dialog passes (vfunc_13 is 0): it stays
        if (treasureMap.EscapeKey()) { Finish(false, "the dialog took Esc itself"); return; }
        await Frames(10);
        if (hud.TreasureMapScripted() == null) { Finish(false, "the dialog closed on its own Esc"); return; }

        // 3. the player's end of the talk (Esc on the talk window: NpcTalk 0 and ResetTalk) closes it
        overs = 0;
        talk.End();
        if (overs != 1) { Finish(false, $"the talk's end raised TalkOver {overs} times"); return; }
        if (!await ClosedWithin(90)) { Finish(false, "the treasure map dialog stayed open after the player ended the talk"); return; }
        await Frames(30);

        // 4. the free talk ("free"), then the talk ending away from the dialog (the npc gone or out of range) closes it
        talk.LiveTalkingForCheck = npc;
        tm = await OpenFromTalk(ItemTreasureMapDialogController.FreeArgument);
        if (tm is not { } t1) { Finish(false, "the second open-dialog action did not open the dialog"); return; }
        if (!t1.Free || !Listed(t1.Maps)) { Finish(false, $"the free open: free {t1.Free}, key list [{string.Join(",", t1.Maps)}]"); return; }
        talk.LiveTalkingForCheck = null;
        if (!await ClosedWithin(90)) { Finish(false, "the treasure map dialog stayed open after the talk ended away from it"); return; }

        // 5. FUN_141adc2c0 closes by id, not by the talk that opened it: a map dialog open before a talk closes at that talk's end
        tm = await OpenFromTalk("");
        if (tm == null) { Finish(false, "the third open-dialog action did not open the dialog"); return; }
        talk.LiveTalkingForCheck = npc;
        talk.LiveTalkingForCheck = null;
        if (!await ClosedWithin(90)) { Finish(false, "the dialog stayed open after a later talk's end (the client closes by id)"); return; }
        Finish(true, $"map {(mapId == 0 ? "none in the data, empty key list" : mapId)}: opened by the talk with the bag's map listed (free and not), kept on its own Esc, closed by the player's end and by the talk ending away from it");
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Finish(false, "timed out"); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
        if (++wait < 30) return;
        hud = h; started = true;
        _ = Told();
    }

    /// <summary>A check that threw says so at once, not that its time ran out.</summary>
    async Task Told()
    {
        try { await Run(); }
        catch (System.Exception e) { Finish(false, e.ToString()); }
    }
}
