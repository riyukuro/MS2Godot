using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui;
using Ms2Godot.Ui;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/talk_hud_hide.tscn) of the HUD during an npc talk. The talk's scene switch (SetSubScene 0x6200031)
/// runs UISceneGamePlay::vfunc_49 (uiscenegame.cpp:1067-1080), which hides the field's layers (CUIService::FUN_141adb4c0(0),
/// uiservice.cpp:1807); the talk scene shows its own again (FUN_141ada6f0, :792) and the talk window is in the cinematic layer
/// (LoadSwf(0x1c), uitalkcinematic.cpp:194). The talk's end runs vfunc_48 (uiscenegame.cpp:1042-1064, FUN_141adb4c0(1)), so the
/// windows come back as they were, the dialogs the player had open among them: no dialog is closed, only its layer is hidden.
/// On the offline HUD with the inventory open, for each route in and out:
/// <list type="bullet">
/// <item>a talk with a field npc (Start: the click and the interact key), ended by Esc (the talk window's key);</item>
/// <item>the same, ended by the talk's End (the close button, the end of the script);</item>
/// <item>the quest postbox's talk without an npc (BeginTalkWithoutNpc), ended by End;</item>
/// <item>a talk open when the field is left (the talk leaves the tree);</item>
/// </list>
/// during the talk every HUD window drawn before it whose layer the talk hides (its controller's LoadLayer) is not drawn, the
/// inventory, exp bar and upper HUD among them, the others still are, and the talk window is drawn; after it every window
/// drawn before is drawn again and the inventory is still open. Quits with 0 when all hold, else 1.
/// </summary>
public partial class TalkHudHideCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new TalkHudHideDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class TalkHudHideDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    readonly ulong startMs = Time.GetTicksMsec();
    HudScene hud;
    NpcTalk talk;
    MovieDialog inventory;
    int wait, failures;
    bool started;

    static object Get(object o, string name) => o?.GetType().GetField(name, Private)?.GetValue(o);
    static void Call(object o, string name, params object[] args)
    {
        foreach (var m in o.GetType().GetMethods(Private))
            if (m.Name == name && m.GetParameters().Length == args.Length) { m.Invoke(o, args); return; }
        throw new System.MissingMethodException(o.GetType().Name, name);
    }
    void Fail(string what) { failures++; GD.Print("talk hud hide: FAIL " + what); }

    void Finish(string what)
    {
        GD.Print("talk hud hide: " + (failures == 0 ? "OK " : "FAIL ") + what);
        GetTree().Quit(failures == 0 ? 0 : 1);
        SetProcess(false);
    }

    async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    /// <summary>The movie is on screen: its view and every canvas item and canvas layer above it are visible.</summary>
    static bool Drawn(MovieDialog d)
    {
        if (!IsInstanceValid(d) || !d.IsInsideTree() || !d.View.IsVisibleInTree()) return false;
        for (Node n = d; n != null; n = n.GetParent())
            if (n is CanvasLayer { Visible: false }) return false;
        return true;
    }

    static string NameOf(MovieDialog d) => d.Host?.Controller?.GetType().Name ?? d.Name;

    static void Collect(Node n, List<MovieDialog> into)
    {
        if (n is MovieDialog d) into.Add(d);
        foreach (var c in n.GetChildren()) Collect(c, into);
    }

    List<MovieDialog> DrawnNow()
    {
        var all = new List<MovieDialog>();
        Collect(GetTree().Root, all);
        return all.Where(Drawn).ToList();
    }

    MovieDialog TalkWindow => Get(talk, "window") as MovieDialog;

    /// <summary>During the talk: the windows drawn before it are drawn exactly when their layer is (the talk's hide), the named
    /// HUD windows are hidden, and the talk window is drawn.</summary>
    void DuringTalk(string route, List<MovieDialog> before)
    {
        if (TalkWindow is not { } w) { Fail($"{route}: no talk window"); return; }
        if (!Drawn(w)) Fail($"{route}: the talk window is not drawn");
        int hidden = 0;
        foreach (var d in before)
        {
            if (!IsInstanceValid(d) || d == w) continue;
            int layer = d.Host.Controller.LoadLayer;
            bool want = layer < 0 || MovieLayerHost.Layers.IsVisible(layer);
            if (Drawn(d) != want) Fail($"{route}: {NameOf(d)} (layer {layer}) is {(Drawn(d) ? "drawn" : "hidden")} during the talk, want {(want ? "drawn" : "hidden")}");
            if (!want) hidden++;
        }
        foreach (var name in new[] { "ExpBarController", "UpperHudController" })
        {
            var d = before.FirstOrDefault(x => NameOf(x) == name);
            if (d == null) Fail($"{route}: {name} was not drawn before the talk");
            else if (Drawn(d)) Fail($"{route}: {name} is drawn during the talk");
        }
        if (Drawn(inventory)) Fail($"{route}: the inventory the player opened is drawn during the talk");
        GD.Print($"talk hud hide: {route}: during the talk {hidden} of {before.Count} windows hidden, talk window drawn {Drawn(w)}");
    }

    /// <summary>After the talk: every window drawn before it is drawn again, the inventory still open, no talk window.</summary>
    void AfterTalk(string route, List<MovieDialog> before)
    {
        if (TalkWindow != null) Fail($"{route}: the talk window is still up");
        var back = before.Where(d => IsInstanceValid(d) && Drawn(d)).Count();
        foreach (var d in before)
            if (IsInstanceValid(d) && !Drawn(d)) Fail($"{route}: {NameOf(d)} did not come back after the talk");
        if (!IsInstanceValid(inventory) || !Drawn(inventory)) Fail($"{route}: the inventory the player opened did not come back");
        GD.Print($"talk hud hide: {route}: after the talk {back} of {before.Count} windows drawn");
    }

    async Task<bool> Until(System.Func<bool> cond, int frames)
    {
        for (int i = 0; i < frames && !cond(); i++) await Frames(1);
        return cond();
    }

    /// <summary>The talk window is loaded and its talk begun (before it the end key does nothing).</summary>
    async Task<bool> TalkReady()
    {
        await Frames(5);
        // the page shown and typed (ontalkcomplete): before it the talk's keys do nothing (FUN_141b1bce0, :533)
        return await Until(() => Get(talk, "side") is Ms2.Ui.Hud.TalkCinematicController { Talking: true } c
            && Get(c, "loaded") is true && Get(c, "shown") != null && Get(c, "talkComplete") is true, 1800);
    }

    async Task<bool> WaitEnded(string route)
    {
        if (await Until(() => TalkWindow == null, 600)) { await Frames(5); return true; }
        Fail($"{route}: the talk did not end (talking {(Get(talk, "side") as Ms2.Ui.Hud.TalkCinematicController)?.Talking})");
        return false;
    }

    async Task<bool> WaitInterval() => await Until(() => talk.TalkIntervalElapsed, 1200);

    FieldNpcs.Placed Npc() => (Get(talk, "npcs") as List<FieldNpcs.Placed>)?.FirstOrDefault(n => n.Row != null && !n.Mob);

    async Task Run()
    {
        talk = NpcTalk.Current;
        if (talk == null) { Fail("the field has no npc talk"); Finish("no talk"); return; }
        var npc = Npc();
        if (npc == null) { Fail("the field has no npc"); Finish("no npc"); return; }
        Call(hud, "ToggleInventory");
        await Frames(30);
        inventory = Get(hud, "inventoryMovie") as MovieDialog;
        if (inventory == null || !Drawn(inventory)) { Fail("the inventory did not open"); Finish("no inventory"); return; }
        var before = DrawnNow();
        GD.Print("talk hud hide: drawn before: " + string.Join(", ", before.Select(d => $"{NameOf(d)}:{d.Host.Controller.LoadLayer}")));

        // 1. Start (the click, the interact key), Esc
        if (!talk.Start(npc)) { Fail("start: the talk did not open"); Finish("no talk"); return; }
        if (!await TalkReady()) Fail("start: the talk did not begin");
        DuringTalk("start, Esc", before);
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = true });
        Input.ParseInputEvent(new InputEventKey { Keycode = Key.Escape, PhysicalKeycode = Key.Escape, Pressed = false });
        await Frames(2);
        // the talk window is the newest entity of input layer 4 (AddToLayer(this, 4), uitalkcinematic.cpp:195), so the key walk
        // (uiswfentitymanager.cpp:296) gives it the Esc before the inventory: the talk ends, the inventory stays open
        if (inventory.Host.Controller.IsClosed) Fail("start, Esc: the Esc closed the hidden inventory");
        if (await WaitEnded("start, Esc")) AfterTalk("start, Esc", before);

        // 2. Start, End (the close button, the script's end)
        if (!await WaitInterval()) Fail("the talk interval did not pass");
        if (!talk.Start(npc)) Fail("start 2: the talk did not open");
        else
        {
            if (!await TalkReady()) Fail("start 2: the talk did not begin");
            DuringTalk("start, end", before);
            talk.End();
            if (await WaitEnded("start, end")) AfterTalk("start, end", before);
        }

        // 3. the quest postbox's talk without an npc
        if (!await WaitInterval()) Fail("the talk interval did not pass");
        var packs = Get(talk, "packs") as Ms2.Formats.Pack.PackSet;
        bool begun = false;
        foreach (var q in NpcTalk.ClientQuests(packs).PostboxQuestIds.Take(400))
            if (begun = talk.BeginTalkWithoutNpc((int)q, NpcTalk.ClientQuests(packs).Quest((int)q)?.StartNpc ?? 0)) break;
        if (!begun) Fail("postbox: no postbox quest has a talk");
        else
        {
            if (!await TalkReady()) Fail("postbox: the talk did not begin");
            DuringTalk("postbox, end", before);
            talk.End();
            if (await WaitEnded("postbox, end")) AfterTalk("postbox, end", before);
        }

        // 4. the field left with the talk open (the talk leaves the tree; the field's nodes are freed with it)
        if (!await WaitInterval()) Fail("the talk interval did not pass");
        if (!talk.Start(npc)) Fail("field leave: the talk did not open");
        else
        {
            if (!await TalkReady()) Fail("field leave: the talk did not begin");
            DuringTalk("field leave", before);
            var parent = talk.GetParent();
            parent.RemoveChild(talk);
            talk.QueueFree();
            await Frames(5);
            foreach (var d in before)
                if (IsInstanceValid(d) && !Drawn(d)) Fail($"field leave: {NameOf(d)} did not come back");
            GD.Print("talk hud hide: field leave: windows back " + before.Count(d => IsInstanceValid(d) && Drawn(d)) + " of " + before.Count);
        }
        Finish("the HUD windows hide for the talk and come back after it, the player's inventory among them");
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Fail("timed out"); Finish("timed out"); return; }
        if (started || GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
        if (++wait < 40) return;
        hud = h; started = true;
        _ = Run();
    }
}
