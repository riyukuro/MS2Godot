using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The arenas for one player: the choice, the request, and a match that is found or lost while the window is open.</summary>
public sealed class ArenaBehaviour : PlacedBehaviour
{
    PvpManager pvp;
    IndividualPvPDialogController C => Field<IndividualPvPDialogController>("arenaDialog");
    public override MovieDialog Dialog => Field<MovieDialog>("arenaMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(ArenaSpot);

    /// <summary>What an arena says of itself is a part of its own: the movie cuts it at the edge where it is longer than a line.</summary>
    public override IEnumerable<WindowPart> Parts => base.Parts.Append(new WindowPart("told", -1, new Rect2(280, 226, 500, 120)));

    public override void Fresh() { pvp = new PvpManager(new PvpRankingList()); PlayStock.Waits(pvp, 0, 4); }
    public override void Open() => Call("HostArena", PlayStock.Arena(Field<UiModel>("hudModel"), pvp));
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("arena", C.Selected.ToString());
        yield return ("pvp", pvp.State + " " + pvp.Selection);
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["takes", var n]: pvp.SetPvPState(1, int.Parse(n)); C.Refresh(); break;
            case ["finds", var n]: pvp.SetPvPState(2, int.Parse(n)); C.Refresh(); break;
            case ["lets"]: pvp.SetPvPState(0, 0); C.Refresh(); break;
            case ["waits", var a, var b]: PlayStock.Waits(pvp, int.Parse(a), int.Parse(b)); C.UpdateWaitTimeLabels(); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over arena 1; over arena 2; over arena 3; over reward 0; over act; over close; out; click arena 3; click arena 2; click act; click arena 1; click act; reopen",
        "server takes 1; over act; click act; click arena 3; click act; server waits 12 3; server finds 1; click arena 1; click act; server lets; click act",
        "server finds 3; click arena 3; click act; server lets; press act; out; release; pull title by 60,40; pull title by -900,0; press close; out; release; click close; reopen",
    };

    public override string Wander(Random r) => r.Next(7) switch
    {
        0 => "click any arena " + r.Next(1, 4),
        1 => "click any act",
        2 => "server " + Pick(r, "takes 1", "takes 3", "finds 1", "finds 3", "lets"),
        3 => "server waits " + r.Next(14) + " " + r.Next(14),
        4 => "over " + Pick(r, "any arena 1", "any arena 3", "any reward 0", "any reward 1", "any act", "any close"),
        5 => "out",
        _ => Pick(r, "reopen", "click any close"),
    };
}

/// <summary>The ranked fights between two players: both pages, the request, and the wish to hear of others' fights.</summary>
public sealed class RankDuelBehaviour : PlacedBehaviour
{
    PvpManager pvp;
    bool hears;
    int sent;
    RankPvPDialogController C => Field<RankPvPDialogController>("rankDuelDialog");
    public override MovieDialog Dialog => Field<MovieDialog>("rankDuelMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    public override ICollection<string> Done => new[] { "SetObserveFlag" };
    protected override Type Spots => typeof(DuelSpot);
    public override bool OwnMiddle => true;

    public override void Fresh()
    {
        pvp = new PvpManager(new PvpRankingList());
        PlayStock.Record(pvp, 1630, 1712, 25);
        PlayStock.History(pvp);
        (hears, sent) = (false, 0);
    }
    public override void Open()
    {
        var c = PlayStock.RankDuel(Field<UiModel>("hudModel"), Field<UiAssets>("assets").Packs, pvp, () => sent++);
        (c.ObserveFlag, c.SetObserveFlag) = (() => hears, on => hears = on);
        Call("HostRankDuel", c);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("duel", pvp.RankDuel.State + " " + hears);
        yield return ("sent", sent.ToString());
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["takes"]: pvp.Apply(new PvpRankDuelRegistered()); C.UpdateRegisterButtons(); break;
            case ["lets"]: pvp.Apply(new PvpRankDuelUnregistered()); C.UpdateRegisterButtons(); break;
            case ["finds"]: pvp.Apply(new PvpRankDuelMatch(true)); C.UpdateRegisterButtons(); break;
            case ["rates", var n]: PlayStock.Record(pvp, int.Parse(n), int.Parse(n) + 60, int.Parse(n) / 40); C.UpdateOwnRecord(); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over shop; over act; over observe; over observeinfo; over grades; over gradeinfo; over close; out; click shop; click grades; click tab 1; click tab 0; reopen",
        "click act; server takes; over act; click act; server lets; click act; server finds; click act; server lets",
        "click observe; click act; click observe; out; server rates 2500; server rates 900; click tab 1; click shop; click tab 1; click tab 0",
        "press act; out; release; press tab 1; out; release; pull title by 60,40; pull title by -900,0; press close; out; release; click close; reopen",
    };

    public override string Wander(Random r) => r.Next(8) switch
    {
        0 => "click any tab " + r.Next(2),
        1 => "click any act",
        2 => "server " + Pick(r, "takes", "lets", "finds"),
        3 => "server rates " + r.Next(500, 3000),
        4 => "over " + Pick(r, "any tab 0", "any tab 1", "any shop", "any act", "any observe", "any observeinfo", "any grades", "any gradeinfo", "any close"),
        5 => "out",
        6 => "click any observe",
        _ => Pick(r, "reopen", "click any shop", "click any grades"),
    };
}

/// <summary>The end of a ranked fight: it is only looked at and left.</summary>
public sealed class DuelResultBehaviour : PlacedBehaviour
{
    PvPRankDuelResultDialogController C => Field<PvPRankDuelResultDialogController>("rankDuelResultDialog");
    public override MovieDialog Dialog => Field<MovieDialog>("rankDuelResultMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    protected override Type Spots => typeof(DuelResultSpot);
    PvpRankDuelResult result;

    public override void Fresh() => result = PlayStock.Won;
    public override void Open()
    {
        var c = PlayStock.DuelResult(Field<UiModel>("hudModel"));
        c.SetResult(result);
        Call("HostDuelResult", c);
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }
    public override IEnumerable<(string, string)> State() { if (C != null) yield return ("result", C.LastRewardText + "|" + C.LastRatingTexts); }

    public override void Server(string what)
    {
        result = what switch { "won" => PlayStock.Won, "lost" => PlayStock.Lost, "even" => PlayStock.Even, _ => throw new ArgumentException(what) };
        C.SetResult(result);
    }

    public override string[] Script => new[] { "over leave; out; press leave; out; release; server lost; server even; server won; click leave; reopen" };
    public override string Wander(Random r) => Pick(r, "over any leave", "out", "server lost", "server even", "server won", "reopen", "click any leave");
}
