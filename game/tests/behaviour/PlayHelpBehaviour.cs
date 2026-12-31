using System;
using System.Collections.Generic;
using System.Linq;
using Ms2.Ui.Shop;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The small window beside someone who fishes or plays: its two buttons, its bait, and the fishing and playing that go on by themselves.</summary>
public sealed class PlayHelpBehaviour : PlacedBehaviour
{
    int[] baits;
    int bait, auto, mode;
    bool longer;
    SystemShopController C => Field<SystemShopController>("systemShop");
    public override MovieDialog Dialog => Field<MovieDialog>("systemShopMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Done => new[] { "ToggleShop", "SetBaitId", "SetAutoFishingCount", "SetAutoInstrumentCount" };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(PlayHelpSpot);
    protected override bool Turns(string part) => part == "icon";

    public override void Fresh()
    {
        baits ??= PlayStock.Baits(Tables).Take(3).ToArray();
        (bait, auto, mode, longer) = (baits[0], 0, 4, true);
    }

    public override void Open()
    {
        Hud.OpenSystemShopDialog(mode);
        var c = C;
        c.GetBaitId = () => bait;
        c.FindBaitItem = id => PlayStock.Bait(Tables, id);
        c.CanUseBait = static _ => true;
        c.HasAutoFishingBuff = () => longer;
        c.CanPlayEnsemble = () => longer;
        c.GetAutoFishingCount = () => auto;
        c.GetAutoInstrumentCount = () => (uint)auto;
        c.SetBaitId = id => bait = id;
        c.SetAutoFishingCount = n => { auto = n; Again(); };
        c.SetAutoInstrumentCount = n => { auto = (int)n; Again(); };
        c.ToggleShop = static _ => 1;
        Again();
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    void Again() { if (C.Mode == 4) C.RefreshFishing(); else C.RefreshInstrument(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("bait", Array.IndexOf(baits, bait).ToString());
        yield return ("goes", mode + " " + longer + " " + auto);
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["gives", var n]: C.OnBaitDropped(PlayStock.Bait(Tables, baits[int.Parse(n)])); break;
            case ["takes"]: C.OnBaitRemoved(); break;
            case ["goes", var n]: auto = int.Parse(n); Again(); break;
            case ["buff", var on]: longer = on == "on"; Again(); break;
            case ["plays"]: C.Mode = mode = 5; Again(); break;
            case ["fishes"]: C.Mode = mode = 4; Again(); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over button 0; over button 1; over bait; out; click button 0; click button 1; reopen",
        "server goes 5; over icon; over button 1; out; click button 1; server goes 3; server goes 0",
        "server gives 1; over bait; out; server takes; over bait; server gives 0; server buff off; over button 0; server buff on; right bait; out; press button 0; out; release; reopen",
        "server plays; over button 0; server goes 5; over icon; out; click button 0; server buff off; server fishes; over button 0; out",
        "pull title by 60,40; pull title by -900,0; click button 0; reopen",
    };

    public override string Wander(Random r) => r.Next(9) switch
    {
        0 => "click any button 0",
        1 => "click any button 1",
        2 => "server goes " + r.Next(4),
        3 => "server buff " + Pick(r, "on", "off"),
        4 => "server " + Pick(r, "plays", "fishes"),
        5 => "over " + Pick(r, "any button 0", "any button 1", "any bait", "any icon"),
        6 => "out",
        7 => "server " + Pick(r, "takes", "gives " + r.Next(2)),
        _ => Pick(r, "reopen", "right any bait"),
    };
}
