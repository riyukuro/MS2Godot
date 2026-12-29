using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Key = Godot.Key;

namespace Ms2Godot.Tests;

/// <summary>What the windows over quests, levels and tables have in common: state of the check's own, given before the first open.</summary>
abstract class TableCase : ProgressCase
{
    protected UiModel Model => D.Field<UiModel>("hudModel");
    protected QuestTable Quests { get { D.Call("QuestLogSource"); return D.Field<QuestTable>("questTable"); } }
    /// <summary>A character of a level, in the middle of the guide quests.</summary>
    protected QuestShotState Guides(int level, int points)
    {
        Model.Player.Level = level;
        var state = QuestShotState.Guides(Quests, level, points);
        D.Set("progressQuests", state);
        return state;
    }
    /// <summary>Presses the movie where the own window has its parts, one picture for each.</summary>
    protected async Task Walk(params (string Name, double X, double Y, bool Press)[] steps)
    {
        await D.Look("first");
        if (!D.WalksAlong) return;
        foreach (var (name, x, y, press) in steps)
        {
            await D.On(x, y, press);
            await D.Seconds(0.8);
            await D.Look(name, aside: press);
        }
    }
    public override Type Page => null;
    public override Task Pictures() => Walk();
    public override Task Mouse(PlacedWindow window) => Task.CompletedTask;
    public override Task Fingers(PhoneWindow page) => Task.CompletedTask;
}

/// <summary>The daily missions with the points for three of their rewards.</summary>
sealed class DailyCase : TableCase
{
    public override string MovieField => "dailyMissionMovie";
    public override string ControllerField => "dailyMission";
    public override bool OwnMiddle => true;
    public override string OwnWord => "$s_dailymission_title";
    // both versions' tables have the window switched off
    public override void Prepare()
    {
        var on = Model.FeatureEnabledByName;
        Model.FeatureEnabledByName = f => f == "DailyMission" || on(f);
        Guides(70, 60);
    }
    public override void Open() => D.Call("OpenDailyMission");
    public override Type Page => typeof(PhoneDailyMissionWindow);
    public override Godot.Rect2? Light => new Godot.Rect2(739, 114, 110, 110);
    DailyMissionController C => (DailyMissionController)D.Controller;
    bool listening;
    public override void Listen() { if (!listening) C.SendGuideReward += id => D.Sent.Add(id); listening = true; }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (DailyMissionWindow)window;
        int row = Enumerable.Range(0, w.View.Rows.Count).First(w.View.CanClaim), reward = w.View.Path.Next;
        await D.Click(DailySpot.Claim, row, 2);
        D.Once<object>("two presses on a mission ask once");
        await D.Look("claimed");
        if (w.View.CanTake(reward)) { await D.Click(DailySpot.Take, reward, 2); D.Once<object>("two presses on a reward ask once"); }
        await D.Click(DailySpot.Group, 1);
        await D.Look("tab1");
        await D.Click(DailySpot.Group, 2);
        await D.Look("tab2");
        await D.Over((int)DailySpot.Mission, w.List.First + 1);
        await D.Look("row-over", aside: false);
        await D.Over((int)DailySpot.Item, w.List.First);
        await D.Seconds(0.8);
        await D.Look("slot-tip", aside: false);
        D.Nothing("looking about");
        w.Path.Bar.MoveTo(w.Path.Bar.Last); w.MarkAll();
        await D.Look("path-end");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneDailyMissionWindow)page;
        int row = Enumerable.Range(0, w.View.Rows.Count).First(w.View.CanClaim), id = w.View.Rows[row].Id;
        await D.Tap(w.List, $"claim {id}", 2);
        D.Once<object>("two taps on a mission ask once");
        await D.Look("claimed");
        await D.Tap(w.List, $"item {id}");
        await D.Look("item");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(w.List, "group 2");
        D.Check(w.View.Group == 2, "a group is chosen");
        await D.Look("tab2");
        await D.Swipe(w.List, 1500);
        await D.Look("swiped");
        D.Nothing("looking about");
    }

    public override Task Pictures() => Walk(("tab1", 16 + 1.5 * 142, 290, true), ("tab2", 16 + 2.5 * 142, 290, true), ("slot-tip", 725, 355, false), ("point-tip", 665, 355, false), ("guide-right", 690, 150, false), ("guide-tip", 400, 120, false));
}

sealed class AdventureCase : TableCase
{
    public override string MovieField => "adventureLevelMovie";
    public override string ControllerField => "adventureLevel";
    public override bool OwnMiddle => true;
    public override void Prepare()
    {
        var p = Model.Player;
        (p.Level, p.AdventureLevel, p.AdventureExp) = (70, 24, 9000);
        foreach (uint level in new uint[] { 1, 2, 3, 5 }) p.AdventureClaimed.Add(level);
        var table = (AdventureLevelTable)D.Call("AdventureLevelTable");
        int i = 0;
        foreach (uint id in Enumerable.Range(1, 100000).Select(n => (uint)n)) if (table.GetMission(id) is var m && !ReferenceEquals(m, Ms2.Ui.Hud.AdventureLevelTable.EmptyMission) && i < 6) { i++; p.AdventureMissions[id] = (i % 3 == 1 ? m.Count : m.Count / 2, i % 3 == 0); }
    }
    public override void Open()
    {
        D.Call("OpenAdventureLevel", new object[] { null });
        ((AdventureLevelController)D.Controller).HasEnabledBuff = static (_, _) => true;
    }
    public override Type Page => typeof(PhoneAdventureLevelWindow);
    AdventureLevelController C => (AdventureLevelController)D.Controller;
    bool listening;
    public override void Listen()
    {
        if (listening) return;
        listening = true;
        C.SendClaimLevel += level => D.Sent.Add(level);
        C.SendClaimMission += mission => D.Sent.Add(mission);
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (AdventureLevelWindow)window;
        int reward = w.View.Path.Next, mission = Enumerable.Range(0, w.View.Missions.Count).First(w.View.CanClaim);
        w.Path.Bar.MoveTo((int)(reward * AdventureLevelWindow.Way.Step)); w.MarkAll();
        await D.Click(AdventureSpot.Take, reward, 2);
        D.Once<int>("two presses on a reward ask once");
        await D.Click(AdventureSpot.Claim, mission, 2);
        D.Once<int>("two presses on a mission ask once");
        await D.Look("claimed");
        C.ClaimAnswered(); C.MissionsAnswered();
        await D.Click(AdventureSpot.Take, reward);
        D.Once<int>("after a refusal it can be asked again");
        C.ClaimAnswered();
        double at = w.Path.Bar.First;
        await D.Click(AdventureSpot.After);
        D.Check(w.Path.Bar.First - at == w.Path.Bar.Unit, "the way goes on by one reward");
        await D.Click(AdventureSpot.Before);
        await D.Click(AdventureSpot.Before);
        await D.Look("prev2");
        w.Path.Bar.MoveTo(0); w.MarkAll();
        await D.Look("start");
        foreach (var (spot, index, name) in new[] { (AdventureSpot.PathItem, 1, "slot-tip"), (AdventureSpot.Ability, 0, "ability-tip"), (AdventureSpot.Item, 0, "mission-tip") })
        {
            await D.Over((int)spot, index);
            await D.Seconds(0.8);
            await D.Look(name, aside: false);
        }
        w.Path.Bar.MoveTo(w.Path.Bar.Last); w.MarkAll();
        await D.Look("path-end");
        D.Nothing("looking about");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneAdventureLevelWindow)page;
        int reward = w.View.Path[w.View.Path.Next].Id;
        uint mission = w.View.Missions[Enumerable.Range(0, w.View.Missions.Count).First(w.View.CanClaim)].Id;
        await D.Tap(w.Path, $"take {reward}", 2);
        D.Once<int>("two taps on a reward ask once");
        await D.Tap(w.List, $"claim {mission}", 2);
        D.Once<int>("two taps on a mission ask once");
        await D.Look("claimed");
        await D.Tap(w.List, "ability 0");
        await D.Look("ability");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Swipe(w.List, 1500);
        await D.Look("swiped");
        D.Nothing("looking about");
    }
    public override Task Pictures() => Walk(("page-over", 751, 232, false), ("next", 751, 232, true), ("prev", 38, 232, true), ("prev2", 38, 232, true), ("start", 38, 232, true), ("goal-tip", 250, 226, false), ("slot-tip", 250, 118, false), ("ability-tip", 75, 403, false), ("mission-tip", 147, 676, false), ("taken", 103, 164, true));
}

sealed class AbilityCase : TableCase
{
    public override string MovieField => "characterAbilityMovie";
    public override string ControllerField => "characterAbility";
    public override bool OwnMiddle => true;
    public override void Prepare()
    {
        Model.Player.Level = 60;
        var c = (CharacterAbilityController)D.Controller;
        c.IsQuestRewarded = _ => true;
        Learned(3);
    }
    void Learned(int count, long reset = 0) => C.Data.Apply(new CharacterAbilityMessage.Loaded([.. C.Table.Abilities.Take(count).Select(a => a.Id)], reset, 3), _ => true);
    CharacterAbilityController C => (CharacterAbilityController)D.Controller;
    public override Type Page => typeof(PhoneCharacterAbilityWindow);
    public override Godot.Rect2? Light => new Godot.Rect2((float)CharacterAbilityWindow.KindX, (float)(CharacterAbilityWindow.RowY(0) + CharacterAbilityWindow.KindDown), (float)CharacterAbilityWindow.KindWidth, (float)CharacterAbilityWindow.KindHeight);
    bool listening;
    public override void Listen()
    {
        if (listening) return;
        listening = true;
        C.SendLearn += id => D.Sent.Add(id);
        C.SendReset += () => D.Sent.Add("reset");
    }

    /// <summary>What only the state of the character makes: abilities above the level, nothing learned, a reset that must wait, not open yet.</summary>
    async Task States()
    {
        Model.Player.Level = 53; Learned(0); C.BuildAbilityTable();
        await D.Look("low");
        Learned(2, DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 3600); C.BuildAbilityTable();
        await D.Look("cooling");
        Learned(C.Table.Abilities.Count() - 5); C.BuildAbilityTable();
        await D.Look("most");
        Model.Player.Level = 60; Learned(3); C.BuildAbilityTable();
        await D.Frames(5);
    }

    int Free => C.Table.Abilities.First(a => !C.Data.IsLearned(a.Id) && a.RequireLevel <= 60).Id;

    public override async Task Mouse(PlacedWindow window)
    {
        await States();
        int id = Free;
        await D.Click(TraitSpot.Learn, id, 2);
        D.Once<int>("two presses on an ability learn once");
        await D.Look("asked");
        C.Data.Apply(new CharacterAbilityMessage.Learned(id), _ => true);
        C.OnAbilityLearned(C.Table.GetAbility(id));
        await D.Look("learned");
        await D.Over((int)TraitSpot.Trait, id);
        await D.Seconds(0.8);
        await D.Look("ability-tip", aside: false);
        await D.Over((int)TraitSpot.Info);
        await D.Seconds(0.8);
        await D.Look("info-tip", aside: false);
        await Reset(() => D.Click(TraitSpot.Reset));
    }

    /// <summary>The reset asks first; no sends nothing, yes sends once.</summary>
    async Task Reset(Func<Task> press)
    {
        await press();
        await D.Seconds(0.5);
        await D.Look("reset-box", measure: false);
        D.Nothing("the question itself");
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
        D.Nothing("no");
        D.Check(D.IsOpen, "Escape shuts the question alone");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneCharacterAbilityWindow)page;
        await States();
        int id = Free;
        await D.Tap(w.List, $"ability {id}");
        await D.Look("ability");
        D.Nothing("a tap on an ability");
        await D.Tap(w.Popup, "learn", 2);
        D.Once<int>("two taps learn once");
        C.Data.Apply(new CharacterAbilityMessage.Learned(id), _ => true);
        C.OnAbilityLearned(C.Table.GetAbility(id));
        await D.Look("learned");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await Reset(() => D.Tap(w.List, "reset"));
    }
    public override void Open() => D.Call("OpenCharacterAbility");
    public override async Task Pictures()
    {
        await D.Look("first");
        if (!D.WalksAlong) return;
        await States();
        // the emblem's box is left out: it stands over the emblem here, beside it in the movie
        await Walk(("ability-tip", 184, 123, false), ("add-over", 184, 172, false), ("info-tip", 744, 752, false));
    }
}

sealed class MasteryCase : TableCase
{
    public override string MovieField => "masteryMovie";
    public override string ControllerField => "mastery";
    public override bool OwnMiddle => true;
    public override void Prepare()
    {
        Model.Player.Level = 60;
        var c = (MasteryController)D.Controller;
        c.Data.Load([0, 40000, 9000, 60000, 1000, 1000, 100000, 1000, 1000, 1000, 1000, 1000]);
        c.ItemCount = id => id % 3 == 0 ? 0 : 7;
        c.ItemCountRank = (id, _) => id % 3 == 0 ? 0 : 7;
        c.ItemCountByTag = _ => 7;
        var house = new HousingState();
        house.Apply(new ResponseCubeHousingGrade(true, 0, 9, 300, [1, 2, 3]));
        c.Housing = () => house;
    }
    public override void Open() => D.Call("OpenMastery");
    public override Type Page => typeof(PhoneMasteryWindow);
    MasteryController C => (MasteryController)D.Controller;
    bool listening;
    public override void Listen()
    {
        if (listening) return;
        listening = true;
        C.SendReward += id => D.Sent.Add(id);
        C.SendHousingReward += grade => D.Sent.Add((int)grade);
    }
    static readonly MasterySpot[] tips = [MasterySpot.PathItem, MasterySpot.Need, MasterySpot.Result];

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (MasteryWindow)window;
        var v = w.View;
        int reward = Enumerable.Range(0, v.Path.Count).First(v.CanClaim);
        w.Path.Bar.MoveTo((int)(reward * MasteryWindow.Way.Step)); w.MarkAll();
        await D.Click(MasterySpot.Take, reward, 2);
        D.Once<int>("two presses on a reward ask once");
        await D.Look("claimed");
        C.OnServerResult(1);
        await D.Click(MasterySpot.Take, reward);
        D.Once<int>("after a refusal it can be asked again");
        double at = w.Path.Bar.First;
        await D.Click(MasterySpot.After);
        D.Check(w.Path.Bar.First - at == w.Path.Bar.Unit, "the way goes on by one reward");
        await D.Click(MasterySpot.Before);
        await D.Click(MasterySpot.Row, w.List.First + 1);
        await D.Look("row2");
        for (int tab = 0; tab < MasteryView.Tabs; tab++)
        {
            if (!v.HasTab(tab)) continue;
            await D.Click(MasterySpot.Tab, tab);
            D.Check(v.Tab == tab, $"tab {tab} opens");
            for (int sub = 0; sub < v.Subs.Count; sub++)
            {
                await D.Click(MasterySpot.Sub, sub);
                D.Check(v.Sub == sub && (v.Rows.Count > 0 || tab == 2 && sub == 0), $"tab {tab}: mastery {sub} has a list");
                await D.Look($"tab{tab}-{sub}");
            }
        }
        await D.Click(MasterySpot.Tab, 0);
        foreach (var spot in tips)
        {
            int i = spot == MasterySpot.PathItem ? w.Path.First : 0;
            if (w.Places.Find(new PlaceHit((int)spot, i)) < 0) continue;
            await D.Over((int)spot, i);
            await D.Seconds(0.8);
            await D.Look("tip-" + spot.ToString().ToLowerInvariant(), aside: false);
        }
        D.Nothing("looking about");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneMasteryWindow)page;
        var v = w.View;
        int reward = v.Path[Enumerable.Range(0, v.Path.Count).First(v.CanClaim)].Id;
        await D.Tap(w.List, "turn");
        await D.Look("rewards");
        await D.Tap(w.List, $"take {reward}", 2);
        D.Once<int>("two taps on a reward ask once");
        await D.Look("claimed");
        await D.Tap(w.List, "turn");
        for (int tab = 0; tab < MasteryView.Tabs; tab++)
        {
            if (!v.HasTab(tab)) continue;
            v.PickTab(tab);
            for (int sub = 0; sub < v.Subs.Count; sub++)
            {
                v.PickSub(sub);
                D.Check(v.Tab == tab && v.Sub == sub && (v.Rows.Count > 0 || tab == 2 && sub == 0), $"tab {tab}: mastery {sub} has a list");
                await D.Look($"tab{tab}-{sub}");
            }
        }
        D.Nothing("looking about");
    }
    public override Task Pictures() => Walk(("prob-tip", 784, 94, false), ("prob-press", 784, 94, true), ("row2", 340, 520, true), ("breeding", 100, 178, true), ("goal-tip", 400, 100 + 133, false), ("prev", 211, 295, true), ("craft", 300, 98, true), ("craft-row", 340, 440, true), ("craft-kind", 100, 178, true), ("leisure", 485, 98, true), ("leisure-2", 100, 178, true), ("leisure-3", 100, 209, true), ("magic", 670, 98, true), ("magic-2", 100, 178, true));
}

sealed class GuideCase : TableCase
{
    public override bool Anew => true;
    public override string MovieField => "levelUpGuideMovie";
    public override string ControllerField => "levelUpGuide";
    public override bool OwnMiddle => true;
    public override void Prepare() => Guides(40, 60);
    public override void Open() => D.Call("OpenLevelUpGuide");
    public override Type Page => typeof(PhoneLevelUpGuideWindow);
    /// <summary>One name of the global data; only a window at about its own size has it on two lines in the movie, a larger one on one line too.</summary>
    const string Early = "The Fire Dragon";
    public override IEnumerable<Godot.Rect2> EarlyBreaks
    {
        get
        {
            if (D.Window is not LevelUpGuideWindow w || D.Drawn >= 1.1f) yield break;
            const double LabelWide = 108, LabelHigh = 42;
            for (int i = 0; i < w.View.Contents.Count; i++)
                if (w.View.Contents[i].Label == Early)
                    yield return new((float)(LevelUpGuideWindow.ListX + LevelUpGuideWindow.PictureX + i % LevelUpGuideWindow.Columns * LevelUpGuideWindow.CellStep + (LevelUpGuideWindow.PictureSize - LabelWide) / 2),
                        (float)(w.List.YOf(i / LevelUpGuideWindow.Columns) + LevelUpGuideWindow.PictureY + LevelUpGuideWindow.PictureSize), (float)LabelWide, (float)LabelHigh);
        }
    }
    LevelUpGuideController C => (LevelUpGuideController)D.Controller;
    bool listening;
    public override void Listen() { if (!listening) C.SendGuideReward += id => D.Sent.Add(id); listening = true; }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (LevelUpGuideWindow)window;
        var v = w.View;
        int next = Enumerable.Range(0, v.Event.Count).First(v.CanTakeEvent);
        w.Event.Bar.MoveTo((int)(next * LevelUpPackageWindow.Way.Step)); w.MarkAll();
        await D.Click(GuideSpot.BoxTake, next, 2);
        D.Once<int>("two presses on a reward of the event ask once");
        await D.Look("box-claimed");
        C.OnQuestUpdated(v.Event[next].Id);
        await D.Click(GuideSpot.BoxAfter);
        double left = w.Corner.X;
        await D.Drag(GuideSpot.BoxBar, 60, 40);
        D.Check(w.Corner.X > left, "the box is moved by its bar");
        await D.Look("box-moved");
        await D.Click(GuideSpot.BoxClose);
        D.Check(!v.EventShown && D.IsOpen, "the box is shut alone");
        int reward = Enumerable.Range(0, v.Path.Count).First(v.CanTake);
        w.Path.Bar.MoveTo((int)(reward * LevelUpPackageWindow.Way.Step)); w.MarkAll();
        await D.Click(GuideSpot.Take, reward, 2);
        D.Once<int>("two presses on a reward ask once");
        await D.Look("claimed");
        C.OnQuestUpdated(v.Path[reward].Id);
        int fifty = Enumerable.Range(0, v.Path.Count).First(i => v.Path[i].Goal >= 50);
        w.Path.Bar.MoveTo((int)(Math.Max(0, fifty - 3) * LevelUpPackageWindow.Way.Step)); w.MarkAll();
        await D.Click(GuideSpot.Goal, fifty);
        D.Check(v.Chosen == v.Path[fifty].Goal && v.Contents.Count > 18, "the level is chosen");
        await D.Look("level");
        await D.Over((int)GuideSpot.Content);
        await D.Seconds(0.8);
        await D.Look("row-tip", aside: false);
        int boss = Enumerable.Range(0, v.Contents.Count).First(i => v.Contents[i].Kind == 1);
        await D.Over((int)GuideSpot.Content, boss);
        await D.Seconds(0.8);
        await D.Look("boss-tip", aside: false);
        int all = v.Contents.Count;
        await D.Click(GuideSpot.Kind, 1);
        D.Check(v.Contents.Count < all && v.Contents.All(c => c.Kind != 1), "the bosses are gone");
        await D.Look("kinds");
        await D.Click(GuideSpot.Kind, 1);
        w.List.Bar.MoveTo(w.List.Bar.Last); w.MarkAll();
        await D.Look("list-end");
        w.Path.Bar.MoveTo(0); w.MarkAll();
        await D.Click(GuideSpot.Goal, -1);
        D.Check(v.Chosen == 1, "the first level is chosen");
        await D.Look("start");
        D.Nothing("looking about");
    }

    /// <summary>An item whose file is read while its row shows takes its place there, without anything else having to happen.</summary>
    async Task ItemsShow(PhoneLevelUpGuideWindow w, string what)
    {
        var canvas = (Ms2Godot.Ui.Native.PhonePageCanvas)D.Canvas;
        int Without() => canvas.BareSlots(w.Path).Count(p => p.Shows is PathReward { Bare: false });
        int first = Without();
        for (int i = 0; i < 50 && Without() > 0; i++) await D.Seconds(0.1);
        D.Check(Without() == 0, $"{what} show their items ({Without()} slots stay empty, {first} at first)");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneLevelUpGuideWindow)page;
        var v = w.View;
        await D.Tap(w.Path, "event");
        D.Check(w.OnEvent, "the event's rewards show");
        await D.Look("event");
        await ItemsShow(w, "the event's rewards");
        int id = v.Event[v.Event.Next].Id;
        await D.Tap(w.Path, $"take {id}", 2);
        D.Once<int>("two taps on a reward ask once");
        C.OnQuestUpdated(id);
        await D.Tap(w.Path, "levels");
        id = v.Path.Next;
        await D.Tap(w.Path, $"take {v.Path[id].Id}", 2);
        D.Once<int>("two taps on a reward ask once");
        C.OnQuestUpdated(v.Path[id].Id);
        id = Enumerable.Range(0, v.Path.Count).First(i => v.Path[i].Goal >= 50);
        await D.Tap(w.Path, $"goal {v.Path[id].Id}");
        D.Check(v.Chosen == v.Path[id].Goal, "the level is chosen");
        await D.Look("level");
        await ItemsShow(w, "the levels' rewards");
        await D.Tap(w.List, $"content {v.Contents.First(c => c.Kind == 1).Id}");
        await D.Look("boss");
        await D.Press(Key.Escape);
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(w.List, "kind 2");
        await D.Look("kinds");
        await D.Tap(w.List, "kind 2");
        await D.Swipe(w.List, 900);
        await D.Look("swiped");
        D.Nothing("looking about");
    }
    public override Task Pictures() => Walk(("event-shut", 971, 337, true), ("level", 505, 230, true), ("row-tip", 55, 320, false), ("prev1", 27, 230, true), ("prev2", 27, 230, true), ("prev3", 27, 230, true), ("prev4", 27, 230, true), ("prev5", 27, 230, true), ("prev6", 27, 230, true), ("prev7", 27, 230, true), ("prev8", 27, 230, true), ("prev9", 27, 230, true), ("start-level", 72, 230, true));
}

sealed class LearningCase : TableCase
{
    public override bool Anew => true;
    public override string MovieField => "learningQuestMovie";
    public override string ControllerField => "learningQuest";
    public override void Prepare()
    {
        Model.Player.Level = 60;
        D.Set("progressQuests", QuestShotState.Played(Quests, 60));
        if (D.Controller is LearningQuestController c) c.State = QuestShotState.Played(Quests, 60);
    }
    public override void Open() => D.Call("OpenLearningQuest");
    public override Type Page => typeof(PhoneLearningQuestWindow);
    LearningQuestController C => (LearningQuestController)D.Controller;
    bool listening;
    public override void Listen() { if (!listening) C.SendStart += id => D.Sent.Add(id); listening = true; }

    /// <summary>The movie of the lesson runs: it has a picture, and another one a moment later.</summary>
    async Task Plays(Func<VideoPlayerNode> film)
    {
        for (int i = 0; i < 40 && film() is not { HasFrame: true }; i++) await D.Seconds(0.1);
        double at = film()?.Time ?? 0;
        await D.Seconds(0.5);
        D.Check(film() is { HasFrame: true } p && p.Time > at, $"the lesson's movie runs ({film()?.MovieName}, {film()?.LastWarning})");
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (LearningQuestWindow)window;
        var v = w.View;
        var canvas = (Ms2Godot.Ui.Native.LearningQuestCanvas)D.Canvas;
        await Plays(() => canvas.Film);
        await D.Look("movie");
        await D.Click(LearningSpot.Start, 0, 2);
        if (v.CanStart) D.Check(D.Sent.Count == 0, "without a home the lesson of the house opens the model house");
        else D.Once<int>("two presses on the button ask once");
        await D.Look("asked");
        C.OnQuestUpdated(C.Rows[C.Chosen].ReqQuest);
        D.Check(v.CanStart, "the answer gives the button back");
        await D.Over((int)(v.Complete.Count > 0 ? LearningSpot.Complete : v.Accept.Count > 0 ? LearningSpot.Accept : LearningSpot.Row));
        await D.Seconds(0.8);
        await D.Look("row-tip", aside: false);
        for (int i = v.Chapters.Count - 1; i >= 0; i--) if (!v.Chapters[i].Open) v.PickRow(v.Rows.ToList().IndexOf(new(i, -1)));
        w.List.Bar.MoveTo(w.List.Bar.Last);
        string film = v.Video;
        await D.Click(LearningSpot.Row, v.Rows.Count - 1);
        D.Check(v.Row == v.Rows.Count - 1, "the last quest is chosen");
        await Plays(() => canvas.Film);
        D.Check(canvas.Film.MovieName == v.Video, $"its own movie runs: {v.Video}, {film} before");
        await D.Look("last");
        D.Nothing("looking about");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneLearningQuestWindow)page;
        var v = w.View;
        await Plays(() => ((Ms2Godot.Ui.Native.PhonePageCanvas)D.Canvas).Film);
        await D.Look("movie");
        await D.Tap(w.Page, "start", 2);
        D.Once<int>("two taps on the button ask once");
        await D.Look("asked");
        C.OnQuestUpdated(C.Rows[C.Chosen].ReqQuest);
        if (v.Complete.Count > 0) { await D.Tap(w.Page, "complete 0"); await D.Look("item"); await D.Press(Key.Escape); }
        D.Check(w.PopupName == null && D.IsOpen, "Back shuts the panel alone");
        await D.Tap(w.Tree, "row 0");
        await D.Look("chapter");
        for (int i = v.Chapters.Count - 1; i >= 0; i--) if (!v.Chapters[i].Open) v.PickRow(v.Rows.ToList().IndexOf(new(i, -1)));
        await D.Swipe(w.Tree, 1200);
        await D.Look("swiped");
        D.Nothing("looking about");
    }
    public override Task Pictures() => Walk(("group", 150, 157, true), ("group-row", 150, 188, true), ("slot-tip", 397, 595, false));
}

sealed class PackageCase : TableCase
{
    public override bool Anew => true;
    public override string MovieField => "levelUpPackageMovie";
    public override string ControllerField => "levelUpPackage";
    public override void Prepare()
    {
        var state = Guides(40, 60);
        static long Level(QuestData q) => q.Conditions[0].Target.FirstValue;
        // the event's own quests; a table without some lends those of the guide's event
        var own = Quests.Quests.Where(q => q is { Type: 5, EventMission: 1, Conditions.Count: 1 } && q.Complete.ChoiceRewards.Any(r => r.ItemId != 0)).DistinctBy(Level).OrderBy(Level).Take(10).Select(q => q.Id).ToList();
        if (own.Count > 2) state.Rewards(own, 3);
        var ids = own.Count > 2 ? own : Quests.CollectType3QuestsByGuideType(2).Where(q => q.Conditions.Count > 0).Take(8).Select(q => q.Id).ToList();
        Godot.GD.Print($"   the package has {ids.Count} quests, {own.Count} of its own: {string.Join(" ", ids)}");
        // the movie does not tell what is in the boxes of the package: some of the guide's event, of which it does, stand beside them
        var levels = ids.Select(id => Level(Quests.Quest(id))).ToHashSet();
        foreach (var q in Quests.CollectType3QuestsByGuideType(2))
        {
            if (q.Conditions.Count == 0 || q.Complete.ChoiceRewards.FirstOrDefault(r => r.ItemId != 0) is not { ItemId: > 0 } r || !levels.Add(Level(q))) continue;
            var drops = new List<(Ms2.Ui.Items.ItemDropEntry, bool)>();
            if (Model.Tables.Items.Get(r.ItemId) is { FunctionArgs.Count: > 0 } box) Model.Tables.IndividualDrops.GetBoxItems(box.FunctionArgInt(box.FunctionArgs.Count - 1, 0), drops);
            Godot.GD.Print($"   a box of the event: quest {q.Id}, level {Level(q)}, {drops.Count} items");
            if (drops.Count > 0) ids.Add(q.Id); else levels.Remove(Level(q));
        }
        ids.Sort((a, b) => Level(Quests.Quest(a)).CompareTo(Level(Quests.Quest(b))));
        var rule = new LevelUpPackageRule();
        rule.Apply(new GameEventMessage(1, [], [], false) { LevelUpPackageEvents = [new LevelUpPackageEvent(1, 1, string.Join(",", ids))] });
        D.Set("levelUpPackageShot", rule);
    }
    public override void Open() => D.Call("OpenLevelUpPackage");
    /// <summary>The title and the items of a box whose items the movie does not tell.</summary>
    public override IEnumerable<Godot.Rect2> OwnParts
    {
        get
        {
            if (D.Window is not LevelUpPackageWindow { View: { Items.Count: > 0 } v }) yield break;
            if (Enumerable.Range(0, v.Path.Count).Any(i => v.Path[i].Goal == v.Chosen && v.Path[i].Reward?.Item?.Data.FunctionArgs.Count == 0))
                yield return new(40, 236, (float)LevelUpPackageWindow.W - 80, 104);
        }
    }
    public override Type Page => typeof(PhoneLevelUpPackageWindow);
    LevelUpPackageController C => (LevelUpPackageController)D.Controller;
    bool listening;
    public override void Listen() { if (!listening) C.SendQuest += id => D.Sent.Add(id); listening = true; }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (LevelUpPackageWindow)window;
        var v = w.View;
        int reward = Enumerable.Range(0, v.Path.Count).First(v.CanTake), other = Enumerable.Range(0, v.Path.Count).First(i => v.Path[i].Goal != v.Chosen);
        w.Path.Bar.MoveTo((int)(reward * LevelUpPackageWindow.Way.Step)); w.MarkAll();
        await D.Click(PackageSpot.Take, reward, 2);
        D.Once<int>("two presses on a reward ask once");
        C.OnQuestUpdated(v.Path[reward].Id);
        await D.Look("claimed");
        w.Path.Bar.MoveTo((int)(other * LevelUpPackageWindow.Way.Step)); w.MarkAll();
        await D.Click(PackageSpot.Goal, other);
        D.Check(v.Chosen == v.Path[other].Goal, "the level is chosen");
        await D.Look("level");
        for (int i = 0; i < v.Path.Count && v.Items.Count == 0; i++)
        {
            v.PickLevel(i);
            if (v.Items.Count == 0) continue;
            w.Path.Bar.MoveTo((int)(i * LevelUpPackageWindow.Way.Step)); w.MarkAll();
            await D.Look("box");
        }
        if (v.Items.Count > 0) { await D.Over((int)PackageSpot.Item); await D.Seconds(0.8); await D.Look("slot-tip", aside: false); }
        w.Path.Bar.MoveTo(0); w.MarkAll();
        await D.Click(PackageSpot.Goal, -1);
        D.Check(v.Chosen == 1 && v.Items.Count == 0, "the first level has no box");
        await D.Look("start");
        w.Path.Bar.MoveTo(w.Path.Bar.Last); w.MarkAll();
        await D.Look("path-end");
        D.Nothing("looking about");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneLevelUpPackageWindow)page;
        var v = w.View;
        int reward = v.Path[Enumerable.Range(0, v.Path.Count).First(v.CanTake)].Id;
        await D.Tap(w.List, $"take {reward}", 2);
        D.Once<int>("two taps on a reward ask once");
        C.OnQuestUpdated(reward);
        await D.Look("claimed");
        await D.Tap(w.List, $"goal {v.Path[v.Path.Count - 1].Id}");
        D.Check(v.Chosen == v.Path[v.Path.Count - 1].Goal, "the level is chosen");
        await D.Look("level");
        D.Nothing("looking about");
    }
    public override Task Pictures() => Walk(("level", 215, 208, true), ("box", 646, 208, true), ("slot-tip", 195, 300, false), ("prev1", 27, 208, true), ("prev2", 27, 208, true), ("prev3", 27, 208, true), ("prev4", 27, 208, true), ("prev5", 27, 208, true), ("prev6", 27, 208, true), ("prev7", 27, 208, true), ("prev8", 27, 208, true), ("start-level", 72, 208, true));
}

sealed class DictionaryCase : TableCase
{
    public override bool Anew => true;
    public override string MovieField => "gameDictionaryMovie";
    public override string ControllerField => "gameDictionary";
    public override void Prepare() => Model.Player.Level = 60;
    public override void Open() => D.Call("OpenGameDictionary", -1, null);
    public override Type Page => typeof(PhoneGameDictionaryWindow);
    GameDictionaryController C => (GameDictionaryController)D.Controller;
    static readonly string[] tabs = ["all", "npcs", "monsters", "items"];
    public override Action<double> Roll => part =>
    {
        if (D.Window is GameDictionaryWindow w) { if (w.List.Bar.MoveTo((int)(part * w.List.Bar.Last))) w.MarkAll(); return; }
        // the wheel's way through the page: a notch moves it by some rows
        if (D.Page is not PhoneGameDictionaryWindow page) return;
        var list = page.List.List;
        page.Wheel(list.View.X + list.View.W / 2, list.View.Y + list.View.H / 2, part * list.Scroll.Max > list.Scroll.Offset ? -3 : 3);
    };

    public override async Task Pictures()
    {
        if (ProgressWindowCheck.Beside) { C.OpenTabWithSearch(0, "", false); await D.Seconds(0.8); }      // what the walk before sought
        await D.Look("first");
        if (!D.WalksAlong) return;
        for (int tab = 1; tab < GameDictionaryView.Tabs; tab++)
        {
            await D.On(14 + 92 * tab + 40, 66, true);
            await D.Seconds(0.8);
            await D.On(100, 200, true);
            await D.Seconds(0.8);
            await D.Look(tabs[tab]);
        }
        // a short item, a boss, and what is not there
        foreach (var (name, tab, text) in Sought())
        {
            C.OpenTabWithSearch(tab, text, true);
            await D.Seconds(0.8);
            await D.Look(name);
        }
    }
    (string, int, string)[] Sought()
    {
        var all = C.Entries;
        return [("boss", 2, all.First(e => e is { Type: 2, LevelOrGrade: 4 }).Name), ("elite", 2, all.First(e => e is { Type: 2, LevelOrGrade: 3 }).Name), ("best", 3, all.First(e => e is { Type: 3, LevelOrGrade: >= 4 }).Name), ("nothing", 0, "xqxq")];
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (GameDictionaryWindow)window;
        var v = w.View;
        for (int tab = 1; tab < GameDictionaryView.Tabs; tab++)
        {
            await D.Click(DictionarySpot.Tab, tab);
            D.Check(v.Tab == tab && v.Rows.Count > 0 && v.Rows.All(e => e.Type == tab), $"the tab lists its own: {v.Rows.Count}");
            await D.Click(DictionarySpot.Row, 0);
            D.Check(v.Row == 0 && v.Detail?.Entry == v.Rows[0], "the entry shows");
            await D.Look(tabs[tab]);
        }
        foreach (var (name, tab, text) in Sought())
        {
            C.OpenTabWithSearch(tab, text, true);
            D.Check(name == "nothing" ? v.Rows.Count == 0 && v.Detail == null : v.Detail != null, $"{name}: {v.Rows.Count} found");
            await D.Look(name);
            D.Check(!w.Dirty, $"{name} is drawn");
        }
        // the longest names end inside the page, which cuts what stands right of it
        foreach (var e in C.Entries.Where(e => e.Type is 1 or 2).DistinctBy(e => e.Name).OrderByDescending(e => e.Name.Length).Take(6).ToList())
        {
            C.OpenTabWithSearch(e.Type, e.Name, true);
            await D.Frames(4);
            const double X = GameDictionaryWindow.PageX + GameDictionaryWindow.PageWidth, Y = GameDictionaryWindow.PageY;
            float bright = await D.Brightest(X - 1, Y + 20, X, Y + GameDictionaryWindow.PageHeight - 20);
            D.Check(v.Detail != null && bright < 0.5f, $"the page cuts the letters of \"{e.Name}\": {bright:0.00}");
        }
        C.OpenTabWithSearch(0, "", false);
        await D.Click(DictionarySpot.Search);
        D.Check(w.Field.Focused, "the field takes the keys");
        await D.Type("a");
        await D.Press(Key.Enter);
        D.Check(v.Search == "a" && v.Rows.All(e => e.Name.Contains('a', StringComparison.OrdinalIgnoreCase)), $"Enter seeks: {v.Search}, {v.Rows.Count}");
        C.OpenTabWithSearch(0, "", false);
        w.List.Bar.MoveTo(w.List.Bar.Last); w.MarkAll();
        await D.Look("list-end");
        await D.Click(DictionarySpot.Row, v.Rows.Count - 1);
        D.Check(v.Row == v.Rows.Count - 1, "the last entry is chosen");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneGameDictionaryWindow)page;
        var v = w.View;
        for (int tab = 1; tab < GameDictionaryView.Tabs; tab++)
        {
            await D.Tap(w.List, $"tab {tab}");
            await D.Tap(w.List, "entry 0");
            D.Check(v.Tab == tab && v.Row == 0 && v.Detail?.Entry == v.Rows[0], "the entry shows");
            await D.Look(tabs[tab]);
        }
        foreach (var (name, tab, text) in Sought())
        {
            C.OpenTabWithSearch(tab, text, true);
            D.Check(name == "nothing" ? v.Rows.Count == 0 && v.Detail == null : v.Detail != null, $"{name}: {v.Rows.Count} found");
            await D.Look(name);
        }
        C.OpenTabWithSearch(0, "", false);
        await D.Swipe(w.List, 2400);
        await D.Look("swiped");
        await D.Tap(w.Bar, "search");
        D.Check(v.Line.Focused, "a tap into the field asks for the keyboard");
        await D.Type("a");
        await D.Look("typing");
        await D.Press(Key.Escape);
        D.Check(D.IsOpen && !v.Line.Focused, "Back leaves the field alone");
        D.Check(v.Rows.All(e => e.Name.Contains('a', StringComparison.OrdinalIgnoreCase)), "leaving the field seeks");
        C.OpenTabWithSearch(0, "", false);
    }
}

sealed class FishingCase : TableCase
{
    public override bool Anew => true;
    public override string MovieField => "fishingBookMovie";
    public override string ControllerField => "fishingBook";
    public override void Prepare()
    {
        var fish = Model.Tables.Fish;
        var caught = new List<FishingMessage.Record>();
        for (int habitat = 0; habitat < 12; habitat++)
            foreach (uint id in fish.IdsByHabitat(habitat, true)) if (id % 3 != 0 && caught.TrueForAll(c => c.Id != id)) caught.Add(new(id, (int)(id % 40) + 1, (int)(id % 4), fish.Get(id).Sizes[id % 3].Max));
        D.Field<FishingBookController>("fishingBook")?.Data.Apply(new FishingMessage.List(caught), true);
        offline = caught;
        uint low = Model.Tables.Fishing.Value(2), high = Model.Tables.Fishing.Value(3);
        Model.Player.FishingMastery = low + (high - low) * 17 / 20;       // the end of the bar stands clear of the words on it
    }
    List<FishingMessage.Record> offline;
    public override void Open()
    {
        if (D.Field<FishingBookController>("fishingBook") == null) { D.Call("FishingBookSide"); D.Field<FishingBookController>("fishingBook").Data.Apply(new FishingMessage.List(offline), true); }
        // one new fish of the first habitat and one of the second: closing the book forgets that they are new
        var book = D.Field<FishingBookController>("fishingBook");
        var fish = Model.Tables.Fish;
        foreach (int habitat in new[] { 0, 1 })
            if (fish.IdsByHabitat(habitat, true).OrderBy(id => fish.Get(id).Mastery).ThenBy(id => fish.Get(id).Rank).Skip(2).FirstOrDefault(id => book.Data.Find(id) != null) is > 0 and var id)
                book.Data.Find(id).IsNew = true;
        D.Call("OpenFishingBook");
    }

    public override async Task Pictures()
    {
        await D.Look("first");
        if (!D.WalksAlong) return;
        // a fish of the second row, the next page, a fish of it, back, and the other habitats
        foreach (var (name, x, y) in new[] { ("fish", 155.0, 368.0), ("page2", 260, 584), ("page2-fish", 232, 292), ("page1", 192, 584), ("sea", 260, 188), ("other", 60, 225), ("special", 260, 225), ("special-fish", 155, 292) })
        {
            await D.On(x, y, true);
            await D.Seconds(0.8);
            await D.Look(name);
        }
        await D.On(80, 292);
        await D.Seconds(0.8);
        await D.Look("over-fish", aside: false);
        await D.On(200, 140);
        await D.Seconds(0.8);
        await D.Look("gauge-tip", aside: false);
    }

    public override Type Page => typeof(PhoneFishingBookWindow);

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (FishingBookWindow)window;
        var v = w.View;
        D.Check(v.Place == 0 && v.Detail?.Id == v.Fish[0].Id, "the first fish shows");
        int known = Enumerable.Range(0, 20).First(i => v.At(i).Known);
        await D.Click(FishingSpot.Fish, known);
        D.Check(v.Detail.Known && v.Detail.Id == v.At(known).Id, "a caught fish shows");
        await D.Look("caught");
        await D.Over((int)FishingSpot.Gauge);
        await D.Seconds(0.8);
        await D.Look("gauge-tip", aside: false);
        await D.Click(FishingSpot.After);
        D.Check(v.Page == 1 && v.Detail.Id == v.At(0).Id, "the page turns and shows its first fish");
        await D.Look("page2");
        await D.Click(FishingSpot.Before);
        for (int tab = 1; tab < FishingBookView.Tabs; tab++)
        {
            await D.Click(FishingSpot.Tab, tab);
            D.Check(v.Tab == tab && v.Page == 0 && v.Fish.Count > 0, $"the habitat shows: {v.Fish.Count}");
            await D.Click(FishingSpot.Fish, Math.Min(2, v.Fish.Count - 1));
            await D.Look("tab" + tab);
        }
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneFishingBookWindow)page;
        var v = w.View;
        uint known = v.Fish.First(f => f.Known).Id;
        await D.Tap(w.List, $"fish {known}");
        D.Check(v.Detail.Id == known, "a caught fish shows");
        await D.Look("caught");
        await D.Swipe(w.List, 900);
        await D.Look("swiped");
        for (int tab = 1; tab < FishingBookView.Tabs; tab++)
        {
            await D.Tap(w.List, $"tab {tab}");
            D.Check(v.Tab == tab && v.Fish.Count > 0, $"the habitat shows: {v.Fish.Count}");
            await D.Look("tab" + tab);
        }
    }
}
