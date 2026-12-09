using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/inventory_talk_route.tscn) of the talk route of the item merge and Change Attributes windows, in
/// the HUD with a LiveSession that has no connection and the field's live NpcTalk:
/// - the npc talk's open-dialog action "ItemMergeOptionDialog" (OpenOrQueueDialog's last branch, uitalkcinematic.cpp:1250)
///   opens the merge window;
/// - the inventory's onClickItemMerge begins the merge smith's talk without the npc (npc 0xa7e618, MergeSmithScriptID 10,
///   uiinventorydialog.cpp:936-941) and the window opens from the talk route; the window's result talk then reports the talk
///   without an npc with the smith's id (RequestResultTalk mode 6: FUN_141b213c0, GetTalkNpcId's m_nSpecialNpc);
/// - onClickItemRemakeOption begins npc 0xa7dabc's talk kind 0x1e and opens the Change Attributes window (mypc.cpp:2699-2716);
/// - onClickUnlimitedEnchant as the movie spells it reaches the HUD (the client compares the names with _stricmp);
/// - the enchant window reports a talk without an npc (FUN_141b213c0) for mode 6 and a field npc's talk for mode 4
///   (uiitemenchantdialog.cpp:566, 747).
/// Quits with 0 when all hold, else 1.
/// </summary>
public partial class InventoryTalkRouteCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        var session = new Net.LiveSession();
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, session);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new InventoryTalkRouteDriver(session));
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

public partial class InventoryTalkRouteDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int MergeSmith = 11003416, RemakeNpc = 11000508;
    readonly Net.LiveSession session;
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    NpcTalk talk;
    int wait;
    bool started;

    public InventoryTalkRouteDriver(Net.LiveSession s) { session = s; }

    void Finish(bool ok, string what)
    {
        typeof(Net.LiveSession).GetProperty("Instance")!.SetValue(null, null);
        if (!session.IsInsideTree()) session.Free();
        GD.Print("inventory talk route: " + (ok ? "OK " : "FAIL ") + what);
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    T Field<T>(string name) where T : class => typeof(HudScene).GetField(name, Private)?.GetValue(hud) as T;
    bool IsOpen(string field) => Field<UiController>(field) is { IsClosed: false };

    async Task<bool> Until(System.Func<bool> ok, int frames)
    {
        for (int i = 0; i < frames && !ok(); i++) await Frames(1);
        return ok();
    }

    /// <summary>The talk without the npc ends (the last page's close): NpcTalk's teardown.</summary>
    void EndTalk() => typeof(NpcTalk).GetMethod("Teardown", Private)!.Invoke(talk, null);

    /// <summary>The talk's own state: the special npc of a talk without an npc and the 0x10 flag (BeginTalkWithoutNpc).</summary>
    int TalkSpecial => (int)typeof(NpcTalk).GetField("specialNpc", Private)!.GetValue(talk);
    bool TalkFlagWithoutNpc => ((int)typeof(NpcTalk).GetField("flags", Private)!.GetValue(talk) & 0x10) != 0;

    /// <summary>FUN_141b213c0 and m_nSpecialNpc as the session reports them (by name: the check also runs on a tree without them).</summary>
    (bool without, int special) TalkWithoutNpc()
    {
        var w = typeof(Net.LiveSession).GetField("TalkWithoutNpc")?.GetValue(session) as System.Func<bool>;
        var s = typeof(Net.LiveSession).GetField("TalkSpecialNpc")?.GetValue(session) as System.Func<int>;
        return (w?.Invoke() ?? false, s?.Invoke() ?? 0);
    }

    /// <summary>The field's live NpcTalk (FieldContents builds it with the player when a LiveSession exists).</summary>
    static NpcTalk FindTalk(Node n)
    {
        if (n is NpcTalk t) return t;
        foreach (var c in n.GetChildren()) if (FindTalk(c) is { } f) return f;
        return null;
    }

    readonly List<string> fails = new();
    void Fail(string what) { fails.Add(what); GD.Print("inventory talk route: step failed: " + what); }

    /// <summary>Ends a running talk and closes the windows the steps open, so a failed step does not hold the next one.</summary>
    async Task Clean()
    {
        if (typeof(NpcTalk).GetField("window", Private)!.GetValue(talk) != null) EndTalk();
        foreach (var f in new[] { "itemMerge", "itemRemake", "unlimitedEnchant", "itemEnchant" }) if (IsOpen(f)) Field<UiController>(f).Close();
        await Frames(30);
    }

    async Task Run()
    {
        talk = FindTalk(GetTree().Root);
        if (talk == null) { Finish(false, "the field has no live npc talk"); return; }

        // 1. the npc talk's open-dialog action (npc 11003416 script 10's ItemMergeOptionDialog), the talk window loaded
        session.TalkDialogs.TalkLoaded = () => true;
        session.RaiseTalkDialogOpen("ItemMergeOptionDialog", "");
        if (!await Until(() => IsOpen("itemMerge"), 120)) Fail("the talk action ItemMergeOptionDialog opened no merge window");
        session.TalkDialogs.TalkLoaded = null;
        await Clean();

        // the inventory over an empty bag
        typeof(Net.LiveSession).GetProperty("Inventory")!.SetValue(session, new Ms2.Net.Packets.InventoryView(session.Items));
        typeof(HudScene).GetMethod("ToggleInventory", Private)!.Invoke(hud, null);
        if (!await Until(() => IsOpen("inventory"), 300)) { Finish(false, "the inventory did not open"); return; }
        var inventory = Field<InventoryController>("inventory");

        // 2. onClickItemMerge: the smith's talk without the npc, then the window from the talk route
        inventory.OnCallback("onClickItemMerge", System.Array.Empty<object>());
        if (TalkSpecial != MergeSmith) Fail($"onClickItemMerge began no talk without the npc (special npc {TalkSpecial}, flag {TalkFlagWithoutNpc})");
        if (!await Until(() => IsOpen("itemMerge"), 600)) Fail($"onClickItemMerge: the merge window did not open (pending {string.Join(",", session.TalkDialogs.Pending)})");
        else
        {
            var result = Field<ItemMergeOptionDialogController>("itemMerge").ResultTalk();
            if (TalkWithoutNpc() != (true, MergeSmith) || session.TalkNpcDataId != MergeSmith || !result.InTalk || result.TalkNpcId != MergeSmith)
                Fail($"the merge result talk: without {TalkWithoutNpc()}, talk npc {session.TalkNpcDataId}, request in talk {result.InTalk} npc {result.TalkNpcId}");
        }
        await Clean();
        // ResetTalk clears m_nSpecialNpc and keeps m_nFlags (uitalkcinematic.cpp:1531-1535): no talk npc is left
        if (TalkWithoutNpc().special != 0 || session.TalkNpcDataId != 0) Fail($"after the talk: without {TalkWithoutNpc()}, talk npc {session.TalkNpcDataId}");

        // 3. onClickItemRemakeOption: npc 0xa7dabc kind 0x1e, then the Change Attributes window
        inventory.OnCallback("onClickItemRemakeOption", System.Array.Empty<object>());
        if (TalkSpecial != RemakeNpc) Fail($"onClickItemRemakeOption began no talk without the npc (special npc {TalkSpecial}, flag {TalkFlagWithoutNpc})");
        if (!await Until(() => IsOpen("itemRemake"), 600)) Fail("onClickItemRemakeOption: the Change Attributes window did not open");
        await Clean();

        // 4. the limit break button as the movie spells it
        inventory.OnCallback("onClickUnlimitedEnchant", System.Array.Empty<object>());
        if (!await Until(() => IsOpen("unlimitedEnchant"), 600)) Fail("onClickUnlimitedEnchant (the movie's spelling) opened nothing");
        await Clean();

        // 5. the enchant's talk mode (vfunc_85 @0x1419bfca0, OnSelectItem uiitemenchantdialog.cpp:747): FUN_141b213c0, a talk
        // without an npc, sends mode 6 with GetTalkNpcId; a field npc's talk sends mode 4. The enchant select's exp button
        // begins npc 0xa7dabe's script 31 talk without the npc, then the talk action opens the enchant window.
        session.TalkDialogs.TalkLoaded = () => true;
        if (session.BeginScriptTalk?.Invoke(EnchantSelectDialogController.ExpNpc, 31) != true) Fail("the exp enchant npc has no script 31");
        session.RaiseTalkDialogOpen(EnchantSelectDialogController.EnchantDialog, EnchantSelectDialogController.ExpMode);
        session.TalkDialogs.TalkLoaded = null;
        if (!await Until(() => IsOpen("itemEnchant"), 600)) Fail("the enchant select's talk opened no enchant window");
        else if (session.EnchantBook.Talk() is var t && t != (true, EnchantSelectDialogController.ExpNpc))
            Fail($"the enchant in a talk without the npc reports {t}, the client sends mode 6 with npc {EnchantSelectDialogController.ExpNpc}");
        await Clean();
        // a field npc's talk: the server's talk type without 0x10 and the npc's object id, no special npc
        typeof(NpcTalk).GetField("flags", Private)!.SetValue(talk, 2);
        session.TalkNpcId = 1;
        if (session.EnchantBook.Talk() is var n && n.Item1) Fail($"the enchant in a field npc's talk reports {n}, the client sends mode 4");
        session.TalkNpcId = 0;

        if (fails.Count > 0) Finish(false, $"{fails.Count} step(s): " + string.Join("; ", fails));
        else Finish(true, "the talk action and the inventory's merge, Change Attributes and limit break buttons open their windows through the talk; the merge result talk names the smith; the enchant reports the talk without an npc");
    }

    async Task RunOrFail()
    {
        try { await Run(); }
        catch (System.Exception e) { var x = e is TargetInvocationException { InnerException: { } inner } ? inner : e; Finish(false, "threw " + x.GetType().Name + ": " + x.Message + "\n" + x.StackTrace); }
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Finish(false, "timed out"); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Ms2Godot.Field.LoadComplete) return;
        if (++wait < 30) return;
        hud = h; started = true;
        _ = RunOrFail();
    }
}
