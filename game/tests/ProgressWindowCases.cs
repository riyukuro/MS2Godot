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
    public override string MovieField => "levelUpGuideMovie";
    public override string ControllerField => "levelUpGuide";
    public override void Prepare() => Guides(40, 60);
    public override void Open() => D.Call("OpenLevelUpGuide");
    public override Task Pictures() => Walk(("event-shut", 971, 337, true), ("level", 505, 230, true), ("row-tip", 55, 320, false), ("prev", 27, 230, true), ("start", 27, 230, true));
}

sealed class LearningCase : TableCase
{
    public override string MovieField => "learningQuestMovie";
    public override string ControllerField => "learningQuest";
    public override void Prepare()
    {
        Model.Player.Level = 60;
        D.Set("progressQuests", QuestShotState.Played(Quests, 60));
        if (D.Controller is LearningQuestController c) c.State = QuestShotState.Played(Quests, 60);
    }
    public override void Open() => D.Call("OpenLearningQuest");
    public override Task Pictures() => Walk(("group", 150, 157, true), ("group-row", 150, 188, true), ("slot-tip", 397, 595, false));
}

sealed class PackageCase : TableCase
{
    public override string MovieField => "levelUpPackageMovie";
    public override string ControllerField => "levelUpPackage";
    public override void Prepare()
    {
        Guides(40, 60);
        var ids = Quests.CollectType3QuestsByGuideType(2).Where(q => q.Conditions.Count > 0).Take(8).Select(q => q.Id);
        var rule = new LevelUpPackageRule();
        rule.Apply(new GameEventMessage(1, [], [], false) { LevelUpPackageEvents = [new LevelUpPackageEvent(1, 1, string.Join(",", ids))] });
        D.Set("levelUpPackageShot", rule);
    }
    public override void Open() => D.Call("OpenLevelUpPackage");
    public override Task Pictures() => Walk(("level", 215, 208, true), ("slot-tip", 195, 300, false), ("prev", 27, 208, true));
}

sealed class DictionaryCase : TableCase
{
    public override string MovieField => "gameDictionaryMovie";
    public override string ControllerField => "gameDictionary";
    public override void Prepare() => Model.Player.Level = 60;
    public override void Open() => D.Call("OpenGameDictionary", -1, null);
    public override Task Pictures() => Walk(("tab2", 200, 98, true), ("row", 100, 200, true), ("row2", 100, 230, true));
}

sealed class FishingCase : TableCase
{
    public override string MovieField => "fishingBookMovie";
    public override string ControllerField => "fishingBook";
    public override void Prepare()
    {
        var fish = Model.Tables.Fish;
        var caught = new List<FishingMessage.Record>();
        for (int habitat = 0; habitat < 12; habitat++)
            foreach (uint id in fish.IdsByHabitat(habitat, true)) if (id % 3 != 0 && caught.TrueForAll(c => c.Id != id)) caught.Add(new(id, (int)(id % 40) + 1, (int)(id % 4), 30 + id % 90));
        D.Field<FishingBookController>("fishingBook")?.Data.Apply(new FishingMessage.List(caught), true);
        offline = caught;
    }
    List<FishingMessage.Record> offline;
    public override void Open()
    {
        if (D.Field<FishingBookController>("fishingBook") == null) { D.Call("FishingBookSide"); D.Field<FishingBookController>("fishingBook").Data.Apply(new FishingMessage.List(offline), true); }
        D.Call("OpenFishingBook");
    }
}
