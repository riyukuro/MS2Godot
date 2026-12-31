using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The lobby of the survival round: the request, the wait, a round that is found or called off, and the reward of a level.</summary>
public sealed class SurvivalLobbyBehaviour : PlacedBehaviour
{
    MapleSurvivalManager survival;
    int sent, ranking;
    MapleSurvivalDialogController C => Field<MapleSurvivalDialogController>("mapleSurvivalLobby");
    UiModel Model => Field<UiModel>("hudModel");
    public override MovieDialog Dialog => Field<MovieDialog>("mapleSurvivalMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded" };
    public override ICollection<string> Done => new[] { "OpenRanking" };
    protected override Type Spots => typeof(LobbySpot);
    public override bool OwnMiddle => true;
    // the light around a reward that was gained goes round, and so does the sign of the search while a round is looked for
    protected override bool Turns(string part) => part == "reward";
    static readonly Rect2 search = new(285, 340, 220, 115), lights = new(40, 620, 250, 95);
    public override IEnumerable<WindowPart> Parts
    {
        get
        {
            var parts = base.Parts;
            if (survival?.State == 1) parts = parts.Prepend(new WindowPart("search", -1, search, Runs: true));
            // the lights reach out over their slots
            if (C?.Native is { Gained: true }) parts = parts.Append(new WindowPart("lights", -1, lights, Runs: true));
            return parts;
        }
    }

    public override void Fresh()
    {
        survival = (MapleSurvivalManager)Call("get_Survival");
        survival.Gms2 = () => Model.Tables.Global;
        survival.Send = _ => sent++;
        (sent, ranking) = (0, 0);
        PlayStock.Waits(survival, false);
        PlayStock.Season(survival, Model, 1530);
        PlayStock.Level(survival, 1, 120, PlayStock.Taken(Model, 0));
    }

    public override void Open()
    {
        Call("OpenMapleSurvival");
        (C.CurrentSeason, C.OpenRanking) = (() => PlayStock.SeasonOf(Model), (_, _) => ranking++);
        C.RefreshSeason();
    }
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C == null) yield break;
        yield return ("survival", survival.State + " " + survival.Level + " " + survival.RewardLevel);
        yield return ("sent", sent + " " + ranking);
    }

    public override void Server(string what)
    {
        switch (what.Split(' '))
        {
            case ["takes"]: PlayStock.Waits(survival, true); break;
            case ["lets"]: PlayStock.Waits(survival, false); break;
            case ["level", var level, "none"]: PlayStock.Level(survival, int.Parse(level), 77, 99999); break;
            case ["level", var level, var n]: PlayStock.Level(survival, int.Parse(level), 77, PlayStock.Taken(Model, int.Parse(n))); break;
            case ["rates", var n]: PlayStock.Season(survival, Model, int.Parse(n)); break;
            default: base.Server(what); break;
        }
    }

    /// <summary>The version gives a reward for each level; the later one has a pass instead.</summary>
    bool Rewards => Model.Tables.MapleSurvival.LevelRewards.Count > 0;

    public override string[] Script => Rewards ? new[]
    {
        "over act; over info; over ranking; over take; over reward 0; over close; out; click ranking; click act; server takes; over act; click act; server lets; reopen",
        "server takes; over reward 0; server level 5000 1; over reward 0; click take; server level 5000 2; server level 5000 none; out; server level 1 1; server lets",
        Last,
    } : new[]
    {
        "over act; over info; over ranking; over close; out; click ranking; click act; server takes; over act; click act; server lets; reopen",
        "server takes; server level 5000 none; out; server level 1 none; server lets",
        Last,
    };
    const string Last = "press act; out; release; server rates 300; server rates 4200; click info; pull title by 60,40; pull title by -900,0; press close; out; release; click close; reopen";

    public override string Wander(Random r) => r.Next(7) switch
    {
        0 or 1 => "click any act",
        2 => "server " + Pick(r, "takes", "lets"),
        3 => "server level " + (r.Next(2) == 0 ? 1 : 5000) + " " + r.Next(0, 3),
        4 => "over " + Pick(r, "any act", "any info", "any ranking", "any take", "any reward 0", "any close"),
        5 => "out",
        _ => Pick(r, "reopen", "click any take", "click any ranking"),
    };
}

/// <summary>The end of a survival round. Leaving asks for the way out of the field once, watching never.</summary>
public sealed class SurvivalResultBehaviour : PlacedBehaviour
{
    MapleSurvivalManager survival;
    int left, watched;
    SurvivalGameResultDialogController C => Field<SurvivalGameResultDialogController>("survivalResult");
    UiModel Model => Field<UiModel>("hudModel");
    public override MovieDialog Dialog => Field<MovieDialog>("survivalResultMovie");
    public override IEnumerable<object> Askers => new object[] { C };
    public override ICollection<string> Ignored => new[] { "Unloaded", "ShowWindow", "ShowHud", "ShowCountdown", "HidePlayInfo", "AreaEffect", "HideDamageEffect" };
    public override ICollection<string> Done => new[] { "Leave", "Watch" };
    protected override Type Spots => typeof(SurvivalResultSpot);
    public override bool MovieCovers => true;

    public override void Fresh()
    {
        survival = (MapleSurvivalManager)Call("get_Survival");
        survival.Gms2 = () => Model.Tables.Global;
        (left, watched) = (0, 0);
        var c = (SurvivalGameResultDialogController)Call("EnsureSurvivalResult", survival);
        (c.ShowDelayMs, c.FeatureEnabled, c.HasLocalPlayer, c.FieldId) = (static () => 0, static _ => true, static () => true, static () => 63000001);
        (c.Leave, c.Watch, c.SquadField) = (() => left++, _ => watched++, static () => false);
        PlayStock.Ends(survival, Model, 1, 58, true, false, 3, true);
        c.CloseAtOnce();        // the word opens the window at once; the script opens it itself
        (left, watched) = (0, 0);
    }

    public override void Open() => Call("OnSurvivalResult");
    public override void CloseAtOnce() { if (Dialog != null) C.CloseAtOnce(); }

    public override IEnumerable<(string, string)> State()
    {
        if (C != null) yield return ("sent", left + " " + watched + " " + C.Watching);
    }

    public override void Server(string what)
    {
        switch (what)
        {
            case "loses": PlayStock.Ends(survival, Model, 7, 1110, true, false, 5, false); break;
            case "practice": PlayStock.Ends(survival, Model, 33, 50, false, false, 0, false); break;
            case "wins": PlayStock.Ends(survival, Model, 1, 58, true, false, 3, true); break;
            default: base.Server(what); break;
        }
    }

    public override string[] Script => new[]
    {
        "over leave; over watch; over bonus; over item 0; over item 2; out; press leave; out; release; press watch; out; release; click leave; server loses; reopen; over item 4; server practice; reopen; server wins; reopen",
        "click watch; reopen",
    };

    public override string Wander(Random r) => Pick(r, "over any leave", "over any watch", "over any item", "over any bonus", "out", "server loses", "server practice", "server wins", "reopen", "click any leave", "click any watch");
}
