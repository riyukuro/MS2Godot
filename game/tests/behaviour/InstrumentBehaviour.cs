using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The instrument: its keys, octaves and pages, the scores that are put in, and a play that the "server" lets begin and end.</summary>
public sealed class InstrumentBehaviour : PlacedBehaviour
{
    InstrumentStock stock;
    PlayInstrumentDialogController C => Field<PlayInstrumentDialogController>("instrumentDialog");
    public override MovieDialog Dialog => Field<MovieDialog>("instrumentMovie");
    public override IEnumerable<object> Askers => new object[] { C, stock.Manager };
    public override ICollection<string> Done => new[] { "Send" };
    public override ICollection<string> Ignored => new[] { "Unloaded", "PcStateChanged", "InstrumentSet", "OpenInventoryAtTab", "LeavePlayState" };
    protected override Type Spots => typeof(InstrumentSpot);
    protected override bool Turns(string part) => part.StartsWith("slot") && C is { Mode: 3 };

    // the light around the score that is played
    protected override IEnumerable<Godot.Rect2> Holders() => C is { Mode: 3 } ? Shown().Where(static p => p.Name == "slot").Select(static p => p.Box) : [];

    public override void Fresh() => stock = new InstrumentStock(Tables, 8, static _ => { });
    public override void Open() => Call("ShowInstrument", stock.Window());
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("octave", C.Octave.ToString());
        yield return ("page", C.TabIndex + " " + C.Kind + " " + C.Mode);
        yield return ("scores", string.Join(' ', C.Scores.Select(s => s == null ? "-" : (s.Uid - InstrumentStock.First).ToString())));
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["gives", var slot, var n]: C.OnCallback("onItemDragEnd", [int.Parse(slot) + 1, (InstrumentStock.First + int.Parse(n)).ToString()]); break;
            case ["plays"]: stock.Plays(C, 95); break;
            case ["ends"]: stock.Ends(C); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over white 1; over black 2; over white 24; over lower; over upper; over tab 1; over fold; over close; out; click white 1; click black 2; click white 13; click black 23",
        "click lower; click lower; click lower; click lower; click upper; click upper; click upper; click upper; click upper; click upper; click upper; click white 5; click lower",
        "press white 3; release; press black 7; out; release; click fold; over fold; out; click fold; over white 3; click fold; reopen",
        "click tab 1; over kind 0; over kind 1; over slot 0; over help; over play; out; click play; click slot 1; click kind 1; click kind 0; click tab 0; click tab 1",
        "click tab 1; server gives 0 1; server gives 1 2; server gives 2 3; over slot 1; out; right slot 1; click slot 0; server gives 0 3; click kind 1; click kind 0; reopen",
        "click tab 1; server gives 0 1; server gives 1 2; click play; server plays; over stop; over slot 0; out; click tab 0; click fold; click fold; click tab 1; server ends; server plays; over slot 1; server ends; over stop; click tab 0",
        "pull title by 60,40; pull title by -900,0; press close; out; release; click white 8; click close; reopen",
    };

    public override string Wander(Random r) => r.Next(10) switch
    {
        0 or 1 => "click any white " + r.Next(14),
        2 => "click any black " + r.Next(10),
        3 => "click " + Pick(r, "any lower", "any upper", "tab 0", "tab 1"),
        4 => "server gives " + r.Next(3) + " " + r.Next(5),
        5 => "over " + Pick(r, "any slot " + r.Next(3), "any play", "tab 1", "close", "any white 7"),
        6 => "right any slot " + r.Next(3),
        7 => "out",
        8 => "click any kind " + r.Next(2),
        _ => Pick(r, "reopen", "release", "press any upper"),
    };
}
