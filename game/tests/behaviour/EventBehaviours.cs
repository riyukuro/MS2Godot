using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Spot = Ms2.Ui.Hud.NativeGlobalPortal.Spot;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The entrance of a mass event: the server says what is held and what can be entered.</summary>
public sealed class EntranceBehaviour : BehaviourWindow
{
    const string One = "s_massive_event_name_oxquiz", Two = "s_massive_event_name_trap_master", Three = "s_massive_event_name_crazy_runner";
    static readonly string[] Names = ["entry 0", "entry 1", "entry 2", "close"];
    GlobalPortalController c;
    int events, heard;

    public override MovieDialog Dialog => Field<MovieDialog>("globalPortalMovie");
    public override bool Drawn => c.PartHost != null;
    public override IEnumerable<object> Askers => new object[] { c };
    public override ICollection<string> Ignored => new[] { "Unloaded", "PlayerLevel", "MinLevel", "SceneId", "RetryDelay", "OpenRequested", "PlaySound" };
    public override ICollection<string> Done => new[] { "IsOpen" };

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        c = (GlobalPortalController)Call("GlobalPortal");
        c.RetryDelay = () => 0;
        c.PlaySound = _ => heard++;
        await Driver.Seconds(1);
    }

    public override void Fresh() => events = heard = 0;
    public override void Open() => Says(One, Two, Three);
    public override void CloseAtOnce() { if (Dialog != null) c.CloseAtOnce(); }

    void Says(string a, string b, string d)
    {
        c.OnPacket(new GlobalPortalPacket.Notice(++events, 1, One, "System_Quiz_Global_Portal", a, b, d));
        c.Update();
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "one": Says(One, "", ""); break;
            case "last": Says("", "", Three); break;
            case "all": Says(One, Two, Three); break;
            case "end": c.OnPacket(new GlobalPortalPacket.End()); break;
            case "dead": c.OnPacket(new GlobalPortalPacket.Other(GlobalPortalPacket.DeadMode)); break;
            default: base.Server(what); break;
        }
    }

    public override Rect2 Area => new(0, 36, 464, 180);
    public override IEnumerable<WindowPart> Parts
    {
        get { for (int i = 0; i < Names.Length; i++) yield return new(Names[i].Split(' ')[0], i < 3 ? i : -1, Box(i)); }
    }

    static Rect2 Box(int i) => NativeGlobalPortal.DesktopBox((Spot)(i + 1)) is var b ? new((float)b.X, (float)b.Y, (float)b.W, (float)b.H) : default;
    public override Vector2 Place(string kind, int index) => kind switch
    {
        "entry" => Box(index).GetCenter(),
        "close" => Box(3).GetCenter(),
        "words" => new(80, 50),
        "picture" => new(400, 130),
        _ => throw new ArgumentException("no part " + kind),
    };

    public override IEnumerable<(string, string)> State()
    {
        yield return ("event", c.EventId.ToString());
        yield return ("shown", (Dialog != null && !c.IsClosed).ToString());
        yield return ("heard", heard.ToString());
        yield return ("entries", string.Join(" | ", c.ButtonLabels));
    }

    public override string[] Script => new[]
    {
        "over entry 0; over entry 1; over entry 2; over close; over words; over picture; out; click entry 1; out",
        "click entry 0; reopen; click entry 2; click words; click picture; right entry 1; out",
        "server one; over entry 1; click entry 1; click entry 0; server last; over entry 2; out; server all; out",
        "press entry 0; out; release; press entry 1; over entry 2; release; press close; out; release; click close; reopen",
        "over entry 0; server one; server end; out; reopen; server dead; click entry 0; key Escape",
        "double entry 0; out",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 or 1 => "over entry " + r.Next(3),
        2 => "click entry " + r.Next(3),
        3 => "server " + Pick(r, "one", "last", "all", "dead"),
        4 => "press entry " + r.Next(3),
        5 => "release",
        6 => Pick(r, "over close", "click words"),
        _ => Pick(r, "out", "reopen"),
    };
}

/// <summary>The pad's menu bar: its keys go the way a pad's go. The mouse passes through it.</summary>
public sealed class PadMenuBehaviour : BehaviourWindow
{
    GamePadMenuController c;

    public override MovieDialog Dialog => Field<MovieDialog>("gamePadMenuMovie");
    public override bool Drawn => c.PartHost != null;
    public override IEnumerable<object> Askers => new object[] { c };
    public override ICollection<string> Ignored => new[] { "Unloaded", "Clock", "EnabledBy", "NewBy", "FilterPasses" };

    public override async Task Prepare()
    {
        for (int i = 0; i < 1200 && Field<UiModel>("hudModel")?.ItemSlotSources == null; i++) await Driver.Frames(1);
        Call("OpenGamePadMenu");
        c = Field<GamePadMenuController>("gamePadMenu");
        c.FilterPasses = _ => false;        // the events held at the moment are another list each time
        c.Close();
        await Driver.Seconds(1);
    }

    public override void Fresh()
    {
        c.ClearEnabled();
        foreach (string at in new[] { "page", "item" }) typeof(GamePadMenuController).GetField(at, Private)!.SetValue(c, 0);
    }
    public override void Open() => Call("OpenGamePadMenu");
    public override void CloseAtOnce() { if (Dialog != null) c.Close(); }

    public override void Server(string what)
    {
        int key = what switch { "up" => 0x92, "down" => 0x93, "left" => 0x94, "right" => 0x95, "go" => 0x39, "start" => 0x91, _ => 0 };
        if (key == 0) { base.Server(what); return; }
        if (c.IsClosed) return;
        Call("GamePadMenuKey", key);
        // the client's cursor is on no row once it went round an end of the bar, and the key up brings it to the last one: ours is there already
        if (c.Native == null && c.Item < 0) c.MoveCursor(0x92);
    }

    public override Rect2 Area => new(0, 0, 1839, 1034);
    public override IEnumerable<WindowPart> Parts { get { yield return new("bar", -1, new(400, 660, 1039, 260)); yield return new("list", -1, new(400, 0, 1039, 660)); } }
    public override Vector2 Place(string kind, int index) => kind switch
    {
        "group" => new(558 + 144 * index, 733),
        "row" => new(558, 609 - 50 * index),
        _ => throw new ArgumentException("no part " + kind),
    };

    public override IEnumerable<(string, string)> State()
    {
        yield return ("shown", (Dialog != null && !c.IsClosed).ToString());
        yield return ("chosen", c.Page + " " + c.Item);
        yield return ("lists", string.Join(",", c.Pages.Values));
    }

    public override string[] Script => new[]
    {
        "server right; server up; server up; server down; server right; server left; server left; server left; server go",
        "over group 0; click group 2; over row 0; click row 1; right row 0; server up; server go; reopen; server right; server go",
        "server start; server down; server down; reopen; key Escape",
    };

    public override string Wander(Random r) => "server " + Pick(r, "up", "down", "left", "right", "start");
}
