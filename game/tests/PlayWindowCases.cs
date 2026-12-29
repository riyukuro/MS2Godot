using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Shop;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>The small window beside someone who fishes or plays: its bait, its shop, and the time that is made longer by itself.</summary>
sealed class PlayHelpCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)PlayHelpSpot.Button];
    public override string MovieField => "systemShopMovie";
    public override string ControllerField => "systemShop";
    SystemShopController C => (SystemShopController)D.Controller;
    int bait, auto, asked, mode = 4;
    bool longer = true;
    List<int> baits;

    public override void Prepare()
    {
        baits = PlayStock.Baits(Model.Tables).Take(3).ToList();
        D.Check(baits.Count >= 2, "the data has baits: " + baits.Count);
        bait = baits[0];
    }

    public override void Open()
    {
        D.Hud.OpenSystemShopDialog(mode);
        var c = D.Field<SystemShopController>("systemShop");
        c.GetBaitId = () => bait; c.SetBaitId = id => bait = id;
        c.FindBaitItem = id => PlayStock.Bait(Model.Tables, id);
        c.CanUseBait = static _ => true;
        c.HasAutoFishingBuff = () => longer; c.CanPlayEnsemble = () => longer;
        c.GetAutoFishingCount = () => auto; c.GetAutoInstrumentCount = () => (uint)auto;
        c.SetAutoFishingCount = n => { auto = n; Again(); }; c.SetAutoInstrumentCount = n => { auto = (int)n; Again(); };
        c.ToggleShop = _ => { asked++; return 1; };
        Again();
    }

    void Again() { var c = D.Field<SystemShopController>("systemShop"); if (c.Mode == 4) c.RefreshFishing(); else c.RefreshInstrument(); }
    async Task Show(string name, int mode, bool longer, int auto, int bait)
    {
        (this.longer, this.auto, this.bait, C.Mode) = (longer, auto, bait, mode);
        Again();
        await D.Seconds(0.6);
        await D.Look(name);
    }

    public override async Task Pictures()
    {
        await Show("fishing", 4, true, 0, baits[0]);
        await Show("longer", 4, true, 5, baits[1]);
        await D.Seconds(0.5);
        await D.Look("longer-later");
        await Show("no-bait", 4, false, 0, 0);
        await Show("only-bait", 4, false, 0, baits[1]);
        await Show("longer-no-bait", 4, true, 0, 0);
        await Show("plays", 5, true, 0, 0);
        await Show("plays-longer", 5, true, 5, 0);
        if (!ProgressWindowCheck.Phone) return;
        // a page that fills the screen opens before the card and after it: the card lies under it both times
        D.Call("OpenAchieve");
        await D.Seconds(0.5);
        Under("a page opened over it");
        D.Hud.CloseSystemShopDialog();
        await D.Seconds(0.5);
        Open();
        await D.Seconds(0.5);
        Under("it opened behind a page");
        D.Field<UiController>("achieve").Close();
        await D.Seconds(0.5);

        void Under(string when) => D.Check(D.Field<MovieDialog>("achieveMovie") is { } page && D.Movie is { } card && card.GetIndex() < page.GetIndex(), $"the card lies over the page: {when}");
    }
}

/// <summary>The line over a watched member of the party.</summary>
sealed class WatchCase : TableCase
{
    public override string MovieField => "observeMovie";
    public override Vector2? Covers => new(254, 115);
    public override string ControllerField => "observeDialog";
    ObserveDialogController C => (ObserveDialogController)D.Controller;

    public override void Prepare() { }
    public override void Open() => D.Call("OpenObserveDialog");

    public override async Task Pictures()
    {
        foreach (string name in new[] { "Al", "Player", "A rather long name" })
        {
            C.State.SetPlayerName(name);
            await D.Seconds(0.6);
            await D.Look("name-" + name.Length);
        }
    }
}

/// <summary>The line over a watched player of a survival round, and the game's message.</summary>
sealed class SurvivalWatchCase : TableCase
{
    public override string MovieField => "survivalObserverMovie";
    public override Vector2? Covers => new(1024, 571);
    public override string ControllerField => "survivalObserver";
    SurvivalObserverDialogController C => (SurvivalObserverDialogController)D.Controller;

    public override void Prepare() { }
    public override void Open()
    {
        D.Call("OpenSurvivalObserver");
        // the question whether to leave is answered with yes at once, and the server ends the watching then
        bool watches = true;
        (C.FieldId, C.Observing, C.AskExit) = (() => 0, () => watches, (_, yes) => { yes(); watches = false; });
    }

    public override async Task Pictures()
    {
        await Show("name", "Player", "");
        await Show("wins", "Player", "Player, Another one wins!");
    }

    async Task Show(string look, string name, string message)
    {
        C.ChangePlayerName(name);
        C.SetGameMessage(message);
        await D.Seconds(0.6);
        await D.Look(look);
    }
}

/// <summary>The arenas for one player: the choice, the wait and the match.</summary>
sealed class ArenaCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)ArenaSpot.Act];
    public override string MovieField => "arenaMovie";
    public override string ControllerField => "arenaDialog";
    // the global movie cuts an arena's lines and its description at their fields' ends
    public override IEnumerable<Rect2> CutTexts => Model.Tables.Global ? [new(12, 46, 261, 150), new(280, 226, 500, 108)] : [];
    IndividualPvPDialogController C => (IndividualPvPDialogController)D.Controller;
    PvpManager pvp;
    IndividualPvPDialogController c;

    public override void Prepare() { pvp = new PvpManager(new PvpRankingList()); PlayStock.Waits(pvp, 0, 4); c = PlayStock.Arena(Model, pvp); }
    public override void Open() => D.Call("HostArena", c);

    public override async Task Pictures()
    {
        await D.Look("first");
        C.OnClickArena(3); await Wait("third");
        C.OnClickArena(1); PlayStock.Waits(pvp, 25, 0); C.UpdateWaitTimeLabels(); await Wait("waits");
        pvp.SetPvPState(1, 1); C.Refresh(); await Wait("registered", 2);
        C.OnClickArena(3); await Wait("registered-third", 1);
        C.OnClickArena(1); pvp.SetPvPState(2, 1); C.Refresh(); await Wait("found");
        pvp.SetPvPState(0, 0); C.Refresh(); await Wait("lost");
    }

    /// <summary>However long an arena's name is, nothing of it is under the seal of the arena the player waits for.</summary>
    public override async Task Mouse(PlacedWindow window)
    {
        pvp.SetPvPState(1, 1); C.Refresh();
        await D.Seconds(3.5);
        var seal = ((Ui.Native.ArenaCanvas)D.Movie.View.Native).SealOn;
        Vector2 from = D.At(seal.Position.X, seal.Position.Y), to = D.At(seal.End.X, seal.End.Y);
        var (name, wait) = (C.Native.NameOf(1), C.Native.WaitOf(1));
        var before = await Pixels();
        C.Native.ShowName(1, string.Concat(Enumerable.Repeat("Wm", 14)), string.Concat(Enumerable.Repeat("Wm ", 20)));
        await D.Seconds(0.5);
        var after = await Pixels();
        int under = 0, beside = 0, wide = (int)(to.X - from.X);
        for (int y = (int)from.Y + 1; y < (int)to.Y; y++)
            for (int x = (int)from.X - 3 * wide; x < (int)to.X; x++)
                if (before.GetPixel(x, y).ToRgba32() != after.GetPixel(x, y).ToRgba32()) { if (x > from.X) under++; else beside++; }
        GD.Print($"   a long name beside the seal at {from} to {to}: {beside} pixels changed, {under} under it");
        D.Check(beside > 50 && under == 0, $"a long name runs under the seal: {under} pixels, {beside} beside it");
        C.Native.ShowName(1, name, wait);
        pvp.SetPvPState(0, 0); C.Refresh();
    }
    async Task<Image> Pixels() { await D.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); return D.GetViewport().GetTexture().GetImage(); }

    async Task Wait(string name, double seconds = 0.6) { await D.Seconds(seconds); await D.Look(name); }
}

/// <summary>The ranked fights between two players: both pages.</summary>
sealed class RankDuelCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)DuelSpot.Shop, (int)DuelSpot.Act, (int)DuelSpot.Grades];
    public override string MovieField => "rankDuelMovie";
    public override bool OwnMiddle => true;
    public override string ControllerField => "rankDuelDialog";
    RankPvPDialogController C => (RankPvPDialogController)D.Controller;
    PvpManager pvp;
    RankPvPDialogController c;

    public override void Prepare() { pvp = new PvpManager(new PvpRankingList()); PlayStock.Record(pvp, 1000, 0, 0); c = PlayStock.RankDuel(Model, D.Field<UiAssets>("assets").Packs, pvp); }
    public override void Open() => D.Call("HostRankDuel", c);

    public override async Task Pictures()
    {
        await D.Look("new");
        PlayStock.Record(pvp, 1630, 1712, 25); PlayStock.History(pvp); C.UpdateOwnRecord(); C.UpdateHistoryRows(); await Wait("record");
        pvp.Apply(new PvpRankDuelRegistered()); C.UpdateRegisterButtons(); await Wait("registered");
        PlayStock.Record(pvp, 2900, 2950, 9999); C.UpdateOwnRecord(); await Wait("over");
        C.SelectTab(1); await Wait("history");
        pvp.Apply(new PvpRankDuelRecords([])); C.UpdateHistoryRows(); await Wait("no-history");
        C.SelectTab(0); pvp.Apply(new PvpRankDuelUnregistered()); C.UpdateRegisterButtons(); await Wait("back");
    }
    async Task Wait(string name) { await D.Seconds(0.6); await D.Look(name); }
}

/// <summary>The end of a ranked fight.</summary>
sealed class DuelResultCase : TableCase
{
    public override string MovieField => "rankDuelResultMovie";
    public override string ControllerField => "rankDuelResultDialog";
    PvPRankDuelResultDialogController C => (PvPRankDuelResultDialogController)D.Controller;
    PvPRankDuelResultDialogController c;

    public override void Prepare()
    {
        // a session has read the items and their names long before a fight ends: its bag shows them
        Item.Create(Model.Tables.Items, PvPRankDuelResultDialogController.RewardItem, 1);
        Model.Tables.StringTableText(1, PvPRankDuelResultDialogController.RewardItem);
        c = PlayStock.DuelResult(Model);
        c.SetResult(PlayStock.Won);
    }
    public override void Open() => D.Call("HostDuelResult", c);

    public override async Task Pictures()
    {
        await D.Seconds(1.5);
        await D.Look("won");
        C.SetResult(PlayStock.Lost); await D.Seconds(1.5); await D.Look("lost");
        C.SetResult(PlayStock.Even); await D.Seconds(1.5); await D.Look("even");
    }
}

/// <summary>The lobby of the survival round: the season, the own level, its reward, and the wait for a round.</summary>
sealed class SurvivalLobbyCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)LobbySpot.Act, (int)LobbySpot.Info, (int)LobbySpot.Ranking, (int)LobbySpot.Take];
    public override string MovieField => "mapleSurvivalMovie";
    public override bool OwnMiddle => true;
    // the movie's button shows only the first word of its label
    public override Rect2? Unlike => new((float)SurvivalLobbyWindow.TakeX, (float)SurvivalLobbyWindow.TakeY, (float)SurvivalLobbyWindow.TakeWide, (float)SurvivalLobbyWindow.TakeHigh);
    public override string ControllerField => "mapleSurvivalLobby";
    MapleSurvivalManager survival;

    public override void Prepare()
    {
        survival = (MapleSurvivalManager)D.Call("get_Survival");
        survival.Gms2 = () => Model.Tables.Global;
        PlayStock.Season(survival, Model, 0);
        PlayStock.Level(survival, 1, 0, 0);
    }

    public override void Open()
    {
        D.Call("OpenMapleSurvival");
        D.Field<MapleSurvivalDialogController>("mapleSurvivalLobby").CurrentSeason = () => PlayStock.SeasonOf(Model);
    }

    public override async Task Pictures()
    {
        var c = (MapleSurvivalDialogController)D.Controller;
        PlayStock.Season(survival, Model, 1530);
        PlayStock.Level(survival, 1, 120, PlayStock.Taken(Model, 2));
        await Wait("level");
        PlayStock.Waits(survival, true); await Wait("waits");
        PlayStock.Level(survival, 5000, 777, PlayStock.Taken(Model, 1)); await Wait("reward");
        PlayStock.Waits(survival, false);
        PlayStock.Season(survival, Model, 4200);
        PlayStock.Level(survival, 9999, 5, 9999); await Wait("most");
        c.CurrentSeason = static () => null; survival.Apply(new SurvivalPacket(SurvivalPacket.SeasonMode) { Season = new(0, 1, 0, "", 0, new int[6]) });
        PlayStock.Level(survival, 1, 0, PlayStock.Taken(Model, 0)); await Wait("no-season");
    }
    async Task Wait(string name) { await D.Seconds(0.8); await D.Look(name); }
}

/// <summary>The end of a survival round: the record above, what it brought below.</summary>
sealed class SurvivalResultCase : TableCase
{
    public override IEnumerable<int> Labelled => [(int)SurvivalResultSpot.Watch, (int)SurvivalResultSpot.Leave];
    public override string MovieField => "survivalResultMovie";
    // the record stands under the upper edge of the screen
    public override Vector2 CoversFrom => new((float)(SurvivalResultWindow.Wide - SurvivalResultWindow.TopWide) / 2, -4000);
    public override string ControllerField => "survivalResult";
    MapleSurvivalManager survival;

    public override void Prepare()
    {
        survival = (MapleSurvivalManager)D.Call("get_Survival");
        survival.Gms2 = () => Model.Tables.Global;
        var c = (SurvivalGameResultDialogController)D.Call("EnsureSurvivalResult", survival);
        (c.ShowDelayMs, c.FeatureEnabled) = (static () => 0, static _ => true);
        End(1, 58, items: 3);
    }

    /// <summary>A round ends. Its word opens the window at once, which has to wait until the check opens it.</summary>
    void End(int place, int of, int items, bool counts = true, bool rose = false, bool bonus = false, int level = 12)
    {
        PlayStock.Ends(survival, Model, place, of, counts, rose, items, bonus, level);
        D.Controller?.CloseAtOnce();
    }

    public override void Open() => D.Call("OnSurvivalResult");

    // the result of an open window never changes: each one is opened with its own
    public override async Task Pictures()
    {
        foreach (var (name, end) in new (string, Action)[]
        {
            ("won", () => End(1, 58, items: 3)), ("bonus", () => End(7, 1110, items: 5, bonus: true)), ("level", () => End(1, 40, items: 2, rose: true)),
            ("unranked", () => End(33, 50, items: 0, counts: false)), ("most", () => End(2, 50, items: 1, level: Model.Tables.MapleSurvival.Levels.Keys.Max())),
        })
        {
            end();
            await D.Frames(3);
            Open();
            await D.Seconds(3.5);
            await D.Look(name);
            if (D.Movie.View.Native is Ui.Native.SurvivalResultCanvas own)
                D.Check(own.GaugeFree > 7.9, $"{name}: the words on the level's gauge leave {own.GaugeFree:0.#} units free at each side");
        }
    }
}
