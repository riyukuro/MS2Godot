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
