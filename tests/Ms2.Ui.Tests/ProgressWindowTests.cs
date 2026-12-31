using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Quest;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The windows of the player's progress as the engine draws them and as a phone's page, each over its real controller and the game's
/// own tables: what gives something is asked for once, whatever is pressed and whenever the server answers.</summary>
[DataFixture, NonParallelizable]
public class ProgressWindowTests
{
    public enum Kind { Trophy, Daily, DailyReward, Adventure, AdventureMission, Ability, Mastery, Package, Guide, GuideEvent, Lesson, Dictionary, Fishing }

    /// <summary>Those with something to take; in a book there is only something to read.</summary>
    static readonly Kind[] Kinds = [.. Enum.GetValues<Kind>().Where(static k => k < Kind.Dictionary)];
    /// <summary>One for each window.</summary>
    static readonly Kind[] Windows = [Kind.Trophy, Kind.Daily, Kind.Adventure, Kind.Ability, Kind.Mastery, Kind.Package, Kind.Guide, Kind.Lesson, Kind.Dictionary, Kind.Fishing];

    /// <summary>A window with something to take, and how it is asked for and answered.</summary>
    sealed class Rig
    {
        public ProgressHand Hand;
        public readonly List<string> Sent = new();
        public OnceEach Claims;
        public long Time = 1000;
        /// <summary>Presses what gives something, whether it is lit or not; what the server says to it.</summary>
        public Action Press, Yes, No, Frame;
        public Func<bool> Lit;
        public Action BeforeSwitch;
        public UiController C;
        public bool Phone => Hand.Page != null;

        Rig Take(UiController c, OnceEach claims)
        {
            (C, Claims) = (c, claims);
            claims.Now = () => Time;
            return this;
        }

        public void Wait(double seconds) { Time += (long)(seconds * 1000); Frame(); Later(); }

        /// <summary>Long enough after a tap that the next one is no double tap.</summary>
        public void Later() => Hand.Run(0.5);

        /// <summary>Scrolls a way until a reward is in sight.</summary>
        void Along(RowList way, double step, int reward) { way.Bar.MoveTo((int)(reward * step)); Hand.Pc.MarkAll(); }

        public static Rig Of(Kind kind, bool phone, PhoneScreen? screen = null, double text = 1) => new Rig().Make(kind, phone, screen, text);

        Rig Make(Kind kind, bool phone, PhoneScreen? screen, double text)
        {
            var d = ProgressData.Of;
            switch (kind)
            {
                case Kind.Trophy: return Trophy(d, phone, screen, text);
                case Kind.Daily or Kind.DailyReward: return Daily(d, kind == Kind.DailyReward, phone, screen, text);
                case Kind.Adventure or Kind.AdventureMission: return Adventure(d, kind == Kind.AdventureMission, phone, screen, text);
                case Kind.Ability: return Ability(d, phone, screen, text);
                case Kind.Package: return Package(d, phone, screen, text);
                case Kind.Guide or Kind.GuideEvent: return Guide(d, kind == Kind.GuideEvent, phone, screen, text);
                case Kind.Lesson: return Lesson(d, phone, screen, text);
                case Kind.Dictionary: return Dictionary(d, phone, screen, text);
                case Kind.Fishing: return Fishing(d, phone, screen, text);
                default: return Mastery(d, phone, screen, text);
            }
        }

        // ---- the trophies: each of the data's, every second one with its rewards waiting

        Rig Trophy(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(60);
            var order = new List<AchieveData>();
            var table = AchieveData.LoadAll(d.Packs, order);
            var book = new AchieveBook(table, order);
            book.Apply(new AchieveMessage.Reload());
            static AchieveProgress P(AchieveData a, bool done) => new((byte)(done ? 3 : 2), 0, done ? a.MaxGrade : a.FirstGrade, a.FirstGrade, false, done ? a.Grade(a.MaxGrade)?.Condition.Goal ?? 1 : 0,
                done ? Enumerable.Range(a.FirstGrade, a.MaxGrade - a.FirstGrade + 1).ToDictionary(g => g, g => 1_700_000_000L + g * 3600) : new());
            book.Apply(new AchieveMessage.Rows([.. order.Select((a, i) => (a.Id, a.FirstGrade, P(a, i % 2 == 0)))]));
            var texts = AchieveTexts.Load(d.Packs, new GameStrings(d.Packs, "en").Languages, s => s, s => s);
            (texts.Data, texts.Find, texts.CommonByKey, texts.TableString) = (book.DataOf, book.Find, d.Tables.Common, d.Tables.StringTableText);
            (texts.TitleName, texts.FeatureOn, texts.Gender, texts.PaletteColors) = (id => d.Tables.TitleName(id), model.IsFeatureEnabled, () => 0, d.Tables.ColorPalettes.Rows);
            var c = new AchieveController(book, texts, AchieveCategory.Load(d.Packs)) { Send = p => { if (p is AchieveRewardRequest) Sent.Add("reward"); } };
            Take(c, c.claims);
            Hand = new(c, model, phone, () => { var h = new AchieveWindowHost(c); return (h, h.Window); }, kit => { var page = new PhoneAchieveWindow(kit); return (page, new PhoneAchieveHost(c, page)); }, screen, text);
            c.Native.PickTab(2);
            Hand.Run(0.1);
            var v = c.Native;
            int row = Enumerable.Range(0, v.Count).First(v.CanClaim), id = v.IdOf(row);
            BeforeSwitch = c.ShowAgain;
            Frame = c.Process;
            Press = () => { if (Phone) Hand.Tap("claim " + id); else { ((AchieveWindow)Hand.Pc).List.Bar.MoveTo((int)((AchieveWindow)Hand.Pc).List.Top(row)); Hand.Pc.MarkAll(); Hand.Click(AchieveSpot.Claim, row); } };
            Lit = () => c.Native.CanClaim(row);
            var a = book.Find(id);
            Yes = () => { book.Apply(new AchieveMessage.Update(id, P(a.Data, true) with { StartGrade = a.Data.MaxGrade + 1 })); Frame(); };
            return this;
        }

        // ---- the quests of the guides

        Rig Daily(ProgressData d, bool reward, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(70);
            var state = QuestShotState.Guides(d.Quests, 70, 60);
            var c = new DailyMissionController { Table = d.Quests, State = state };
            c.SendGuideReward += id => Sent.Add("quest " + id);
            Take(c, c.claims);
            c.Opened();
            Hand = new(c, model, phone, () => { var h = new DailyMissionWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneDailyMissionWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            var v = c.Native;
            int at = reward ? Enumerable.Range(0, v.Path.Count).FirstOrDefault(v.CanTake, -1) : Enumerable.Range(0, v.Rows.Count).FirstOrDefault(v.CanClaim, -1);
            if (at < 0) Assert.Ignore("the data has no such missions");
            int quest = reward ? v.Path[at].Id : v.Rows[at].Id;
            Frame = c.Update;
            Press = () =>
            {
                if (Phone) Hand.Tap((reward ? "take " : "claim ") + quest);
                else if (reward) { Along(((DailyMissionWindow)Hand.Pc).Path, DailyMissionWindow.Way.Step, at); Hand.Click(DailySpot.Take, at); }
                else Hand.Click(DailySpot.Claim, at);
            };
            Lit = () => reward ? c.Native.CanTake(at) : c.Native.CanClaim(at);
            Yes = () => { state.Reward(quest); c.OnQuestUpdated(quest); Frame(); };
            return this;
        }

        // ---- the adventure level

        Rig Adventure(ProgressData d, bool mission, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(70);
            var p = model.Player;
            (p.AdventureLevel, p.AdventureExp) = (24, 9000);
            foreach (uint level in new uint[] { 1, 2, 3, 5 }) p.AdventureClaimed.Add(level);
            var table = AdventureLevelTable.Load(d.Table("adventurelevelreward"), d.Table("adventurelevelability"), d.Table("adventurelevelmission"), d.Available, true, d.Tables.Additional);
            int found = 0;
            for (uint id = 1; id < 100000 && found < 3; id++)
                if (table.GetMission(id) is var m && !ReferenceEquals(m, AdventureLevelTable.EmptyMission)) p.AdventureMissions[id] = (++found == 1 ? m.Count : m.Count / 2, found == 3);
            var c = new AdventureLevelController { Table = table, HasEnabledBuff = static (_, _) => true };
            c.SendClaimLevel += level => Sent.Add("level " + level);
            c.SendClaimMission += id => Sent.Add("mission " + id);
            Take(c, mission ? c.missionClaims : c.claims);
            Hand = new(c, model, phone, () => { var h = new AdventureLevelWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneAdventureLevelWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            var v = c.Native;
            int at = mission ? Enumerable.Range(0, v.Missions.Count).FirstOrDefault(v.CanClaim, -1) : v.Path.Next;
            Assert.That(at, Is.GreaterThanOrEqualTo(0));
            uint what = mission ? v.Missions[at].Id : (uint)v.Path[at].Id;
            Frame = c.Update;
            Press = () =>
            {
                if (Phone) Hand.Tap((mission ? "claim " : "take ") + what);
                else if (!mission) { Along(((AdventureLevelWindow)Hand.Pc).Path, AdventureLevelWindow.Way.Step, at); Hand.Click(AdventureSpot.Take, at); }
                else Hand.Click(AdventureSpot.Claim, at);
            };
            Lit = () => mission ? c.Native.CanClaim(at) : c.Native.CanTake(at);
            No = () => { if (mission) c.MissionsAnswered(); else c.ClaimAnswered(); };
            Yes = () =>
            {
                if (mission) p.AdventureMissions[what] = p.AdventureMissions[what] with { Complete = true }; else p.AdventureClaimed.Add(what);
                No();
                if (mission) c.RefreshMissionList(); else c.RefreshLevelGuide();
            };
            return this;
        }

        // ---- the abilities

        Rig Ability(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(60);
            if (!model.IsFeatureEnabled(Feature.CharacterAbility)) Assert.Ignore("the data has no abilities");
            model.Player.Mesos = 1_000_000_000;
            var table = CharacterAbilityTable.Load(d.Table("characterabilitycategory"), d.Table("characterability"), d.Available, key => d.Tables.Common(key));
            var c = new CharacterAbilityController { Table = table, IsQuestRewarded = _ => true, ShowBox = Boxes.Add, NextBox = () => { } };
            c.SendLearn += id => Sent.Add("learn " + id);
            c.SendReset += () => Sent.Add("reset");
            c.Data.Apply(new CharacterAbilityMessage.Loaded([.. table.Abilities.Take(2).Select(a => a.Id)], 0, 3), _ => true);
            Take(c, c.learning);
            Hand = new(c, model, phone, () => { var h = new CharacterAbilityWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneCharacterAbilityWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            int id = table.Abilities.First(a => !c.Data.IsLearned(a.Id) && a.RequireLevel <= 60).Id;
            Frame = () => c.Process((ulong)Time);
            Press = () => { if (Phone) { if (!Hand.Has("learn")) Hand.Tap("ability " + id); Hand.Tap("learn"); } else Hand.Click(TraitSpot.Learn, id); };
            Lit = () => c.Native.CanLearn(id);
            Yes = () => { c.Data.Apply(new CharacterAbilityMessage.Learned(id), _ => true); c.OnAbilityLearned(table.GetAbility(id)); };
            return this;
        }
        public readonly List<MessageBoxData> Boxes = new();

        // ---- the masteries

        Rig Mastery(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(60);
            var c = new MasteryController { Table = d.Tables.MasteryRecipes, Data = new MasteryData(), ItemCount = static _ => 7, ItemCountRank = static (_, _) => 7, ItemCountByTag = static _ => 7, ShowBox = Boxes.Add, Notice = _ => { } };
            c.Data.Load([0, 40000, 9000, 60000, 1000, 1000, 100000, 1000, 1000, 1000, 1000, 1000]);
            c.SendReward += id => Sent.Add("level " + id);
            Take(c, c.claims);
            Hand = new(c, model, phone, () => { var h = new MasteryWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneMasteryWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            var v = c.Native;
            int at = Enumerable.Range(0, v.Path.Count).First(v.CanClaim), id = v.Path[at].Id;
            Frame = () => c.Process((ulong)Time);
            Press = () =>
            {
                if (Phone) { if (!Hand.Has("take " + id) && !Hand.Says().Contains('\u2713')) Hand.Tap("turn"); Hand.Tap("take " + id); }
                else { Along(((MasteryWindow)Hand.Pc).Path, MasteryWindow.Way.Step, at); Hand.Click(MasterySpot.Take, at); }
            };
            Lit = () => c.Native.CanClaim(at);
            No = () => c.OnServerResult(1);
            BeforeSwitch = c.Keep;
            Yes = () => { c.Data.MarkReceived(id); c.AddLevelGuide(id / 1000, id % 1000); };
            return this;
        }

        // ---- the level up package

        Rig Package(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(40);
            static long Level(QuestData q) => q.Conditions[0].Target.FirstValue;
            var ids = d.Quests.Quests.Where(q => q is { Type: 5, EventMission: 1, Conditions.Count: 1 } && q.Complete.ChoiceRewards.Any(r => r.ItemId != 0)).DistinctBy(Level).OrderBy(Level).Take(10).Select(q => q.Id).ToList();
            if (ids.Count < 3) Assert.Ignore("the data has no package");
            var state = QuestShotState.Guides(d.Quests, 40, 60);
            state.Rewards(ids, 3);
            Quests = state;
            var rule = new LevelUpPackageRule();
            rule.Apply(new GameEventMessage(1, [], [], false) { LevelUpPackageEvents = [new LevelUpPackageEvent(1, 1, string.Join(",", ids))] });
            var c = new LevelUpPackageController { Table = d.Quests, State = state, Rule = rule };
            c.SendQuest += id => Sent.Add("quest " + id);
            Take(c, c.claims);
            Hand = new(c, model, phone, () => { var h = new LevelUpPackageWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneLevelUpPackageWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            BeforeSwitch = c.Keep;
            var v = c.Native;
            int at = Enumerable.Range(0, v.Path.Count).First(v.CanTake), quest = v.Path[at].Id;
            Frame = c.Update;
            Press = () =>
            {
                if (Phone) Hand.Tap("take " + quest);
                else { Along(((LevelUpPackageWindow)Hand.Pc).Path, LevelUpPackageWindow.Way.Step, at); Hand.Click(PackageSpot.Take, at); }
            };
            Lit = () => c.Native.CanTake(at);
            Yes = () => { state.Reward(quest); c.OnQuestUpdated(quest); Frame(); };
            return this;
        }

        // ---- the level-up guide, its own way and that of the event's box

        Rig Guide(ProgressData d, bool ofEvent, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(40);
            model.Player.JobGroup = 30;
            Quests = QuestShotState.Guides(d.Quests, 40, 60);
            var c = new LevelUpGuideController { Table = d.Quests, State = Quests, Rows = LevelUpGuideController.LoadContents(d.Table("recommendcontents"), d.Available), ShowBox = Boxes.Add };
            c.SendGuideReward += id => Sent.Add("quest " + id);
            c.OpenWorldMap += (_, _) => Opened++;
            c.OpenDungeonRoom += _ => Opened++;
            c.OpenDialog += _ => Opened++;
            Take(c, c.claims);
            Hand = new(c, model, phone, () => { var h = new LevelUpGuideWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneLevelUpGuideWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            BeforeSwitch = c.Keep;
            var v = c.Native;
            var way = ofEvent ? v.Event : v.Path;
            int at = Enumerable.Range(0, way.Count).FirstOrDefault(ofEvent ? v.CanTakeEvent : v.CanTake, -1);
            if (at < 0) Assert.Ignore("the data has no such rewards");
            int quest = way[at].Id;
            if (!ofEvent) v.ShutEvent();
            Frame = c.Update;
            Press = () =>
            {
                if (Phone) { if (ofEvent && !((PhoneLevelUpGuideWindow)Hand.Page).OnEvent) Hand.Tap("event"); Hand.Tap("take " + quest); return; }
                var w = (LevelUpGuideWindow)Hand.Pc;
                Along(ofEvent ? w.Event : w.Path, LevelUpPackageWindow.Way.Step, at);
                Hand.Click(ofEvent ? GuideSpot.BoxTake : GuideSpot.Take, at);
            };
            Lit = () => ofEvent ? c.Native.CanTakeEvent(at) : c.Native.CanTake(at);
            Yes = () => { Quests.Reward(quest); c.OnQuestUpdated(quest); Frame(); };
            return this;
        }

        // ---- the learning quests: a lesson can be begun again until its chapter is done

        Rig Lesson(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(60);
            Quests = QuestShotState.Played(d.Quests, 60);
            var c = new LearningQuestController { Table = d.Quests, State = Quests, Rows = LearningQuestController.Load(d.Elements("learningquest", "learning"), d.Quests), HasLocalPlayer = () => true, PlayerLevel = () => 60, HasNoHome = () => true };
            c.SendStart += id => Sent.Add("lesson " + id);
            c.OpenModelHouse += () => Opened++;
            Take(c, c.claims);
            if (!c.PickFirst(false)) Assert.Ignore("the data has no lesson to begin");
            Hand = new(c, model, phone, () => { var h = new LearningQuestWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneLearningQuestWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            BeforeSwitch = c.Keep;
            Frame = c.Update;
            Press = () => { if (Phone) Hand.Tap("start"); else Hand.Click(LearningSpot.Start); };
            Lit = () => c.Native.CanStart;
            Yes = () =>
            {
                int quest = c.Rows[int.Parse(Sent[0]["lesson ".Length..])].ReqQuest;
                foreach (uint id in d.Quests.QuestIdsByChapter(d.Quests.Quest(quest).Chapter)) Quests.Rewards([(int)id], 0);
                c.OnQuestUpdated(quest);
                Frame();
            };
            return this;
        }

        // ---- the dictionary

        Rig Dictionary(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var c = new GameDictionaryController { Words = d.Quests.Words, Npcs = d.Npcs, Meta = d.Meta };
            (C, Claims) = (c, new OnceEach());
            Hand = new(c, d.Model(60), phone, () => { var h = new GameDictionaryWindowHost(c); return (h, h.Window); }, kit => { var page = new PhoneGameDictionaryWindow(kit); return (page, new PhoneGameDictionaryHost(c, page)); }, screen, text);
            BeforeSwitch = c.Keep;
            Frame = static () => { };
            // an entry of each kind after the other
            int tab = 0;
            Press = Yes = () => { c.OpenTabWithSearch(++tab, "", true); Hand.Run(0.2); };
            return this;
        }

        // ---- the fishing book: most fish caught, each with one medal or another, one of them new

        Rig Fishing(ProgressData d, bool phone, PhoneScreen? screen, double text)
        {
            var model = d.Model(60);
            var data = new FishingBookData();
            var caught = new List<FishingMessage.Record>();
            for (int habitat = 0; habitat < 12; habitat++)
                foreach (uint id in model.Tables.Fish.IdsByHabitat(habitat, true)) if (id % 3 != 0) caught.Add(new(id, (int)(id % 40) + 1, (int)(id % 4), 30 + id % 90));
            data.Apply(new FishingMessage.List(caught), true);
            var c = new FishingBookController { Data = data, ReplaceBoldWords = s => d.Quests.Words.ReplaceBoldWords(s) };
            (C, Claims) = (c, new OnceEach());
            Hand = new(c, model, phone, () => { var h = new FishingBookWindowHost(c); return (h, h.Window); },
                kit => { var page = new PhoneFishingBookWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); }, screen, text);
            BeforeSwitch = c.Keep;
            Frame = static () => { };
            Press = () => { var v = c.Native; v.PickFish(v.Fish.First(f => f.Known).Id); };
            Yes = () => c.Native.PickTab(3);
            return this;
        }

        public QuestShotState Quests;
        public int Opened;
    }

    /// <summary>A guide's arrow at the mastery window's tab buttons and bars finds them in the engine's window and on the phone's page.</summary>
    [GameData]
    [Test]
    public void AGuideFindsTheMasteryTabsAndBars([Values] bool phone)
    {
        var r = Rig.Of(Kind.Mastery, phone);
        r.Hand.Run(0.3);
        foreach (string name in new[] { "m_manufacturing", "m_leisure" })
            Assert.That(GuidePlaces.Of(r.C.Host, name), Is.Not.Null, name + (phone ? " on the phone" : " drawn"));
        if (phone) Assert.That(GuidePlaces.Of(r.C.Host, "m_scrollBar"), Is.Null, "the phone has no bar of the list to point at");
        else foreach (string name in new[] { "m_subTab", "m_scrollBar" }) Assert.That(GuidePlaces.Of(r.C.Host, name), Is.Not.Null, name);
        Assert.That(GuidePlaces.Of(r.C.Host, "m_noSuchControl"), Is.Null);
    }

    /// <summary>Two quick presses, and presses while the answer is out, ask once; so does the other form the window is shown in meanwhile.</summary>
    [GameData]
    [Test]
    public void WhatGivesSomethingIsAskedForOnce([ValueSource(nameof(Kinds))] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        Assert.That((r.Sent.Count, r.Lit()), Is.EqualTo((0, true)));
        r.Press();
        r.Press();
        r.Hand.Run(1);
        r.Press();
        Assert.That((r.Sent.Count, r.Lit()), Is.EqualTo((1, false)), "it waits");
        r.Hand.Switch(!phone, r.BeforeSwitch);
        if (kind == Kind.Trophy) r.Hand.Run(0.2);
        Assert.That(r.Lit(), Is.False, "the other form waits for the same answer");
        r.Press();
        Assert.That(r.Sent, Has.Count.EqualTo(1));
        r.Hand.Switch(phone, r.BeforeSwitch);
        r.Press();
        Assert.That(r.Sent, Has.Count.EqualTo(1), "and back");
    }

    [GameData]
    [Test]
    public void ATakenRewardIsNotTakenAgain([ValueSource(nameof(Kinds))] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        r.Press();
        r.Yes();
        r.Hand.Run(1);
        Assert.That((r.Claims.Any, r.Lit()), Is.EqualTo((false, false)), "nothing is out, and nothing is left to take");
        r.Yes();
        r.Hand.Run(1);
        Assert.That((r.Lit(), r.Sent.Count), Is.EqualTo((false, 1)), "the answer comes twice");
    }

    /// <summary>The answer comes while the window is closed: the window that opens next waits for nothing.</summary>
    [GameData]
    [Test]
    public void AnAnswerToAClosedWindowCounts([ValueSource(nameof(Kinds))] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        r.Press();
        Assert.That(r.Claims.Any, Is.True);
        r.C.Close();
        r.Hand.Close();
        r.Frame = static () => { };      // a closed window has no frames
        r.Yes();
        r.Hand.Reopen(phone);
        Assert.That(r.Claims.Any, Is.False);
    }

    /// <summary>The server takes one press for everything each 500 ms, also from a window that was closed and opened between.</summary>
    [GameData]
    [Test]
    public void TheGapOfThePressForEverythingOutlastsAClose([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone);
        var c = (AchieveController)r.C;
        var sent = new List<Ms2.Net.Extended.TrophyClaimAll>();
        c.Send = p => { if (p is Ms2.Net.Extended.TrophyClaimAll all) sent.Add(all); };
        long now = 10_000;
        Ms2.Ui.Extended.ClaimAllTrophies.Attach(c, new() { Connected = () => true, LoggedIn = () => true, Data = _ => true }).Now = () => now;
        c.Many.Press();
        Assert.That(sent, Has.Count.EqualTo(1));
        r.C.Close();
        r.Hand.Close();
        r.Hand.Reopen(phone);
        c.claims.End(sent[0].Ids[0]);
        now += Ms2.Net.Extended.TrophyClaimAll.GapMs - 1;
        c.Many.Press();
        Assert.That(sent, Has.Count.EqualTo(1));
        now++;
        c.Many.Press();
        Assert.That(sent, Has.Count.EqualTo(2));
    }

    /// <summary>What the server says about housing does not answer a reward of another mastery.</summary>
    [GameData]
    [Test]
    public void AWordAboutHousingAnswersHousingAlone([Values] bool open)
    {
        var r = Rig.Of(Kind.Mastery, false);
        r.Press();
        r.Claims.Begin(-3);
        if (!open) { r.C.Close(); r.Hand.Close(); }
        ((MasteryController)r.C).UpdateHousing();
        Assert.That((r.Claims.Any, r.Claims.Out(-3)), Is.EqualTo((true, false)));
    }

    /// <summary>The kind and the grade of the runes stay chosen when the window changes its form; a new open starts from the job's own.</summary>
    [GameData]
    [Test]
    public void TheChosenRunesStayInTheOtherForm([Values] bool phone)
    {
        var r = Rig.Of(Kind.Mastery, phone);
        var c = (MasteryController)r.C;
        if (!c.Native.HasRunes) Assert.Ignore("the data has no runes");
        c.Show(MasteryView.RuneTab, 0);
        int first = c.Native.Slot, slot = first == 2 ? 1 : 2, grade = Enumerable.Range(1, MasteryView.Grades - 1).FirstOrDefault(c.Native.HasGrade);
        c.Native.PickSlot(slot);
        c.Native.PickGrade(grade);
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Tab, c.Native.Slot, c.Native.Grade), Is.EqualTo((MasteryView.RuneTab, slot, grade)));
        r.C.Close();
        r.Hand.Close();
        r.Hand.Reopen(phone);
        Assert.That((c.Native.Tab, c.Native.Slot, c.Native.Grade), Is.EqualTo((MasteryView.RuneTab, first, 0)), "a new open");
    }

    /// <summary>What the server refuses, or says nothing to, can be asked for again, once for each press; an answer that comes later still counts.</summary>
    [GameData]
    [Test]
    public void ARefusalOrSilenceGivesTheButtonBack([ValueSource(nameof(Kinds))] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        r.Press();
        if (r.No != null)
        {
            r.Hand.Redraws("refused", r.No);
            r.Later();
            Assert.That(r.Lit(), Is.True, "refused");
            r.Press(); r.Press();
            Assert.That(r.Sent, Has.Count.EqualTo(2));
        }
        int before = r.Sent.Count;
        r.Wait(OnceEach.Waits - 0.1);
        Assert.That(r.Lit(), Is.False);
        r.Hand.Redraws("no answer came", () => r.Wait(0.2));
        Assert.That(r.Lit(), Is.True, "no answer came");
        r.Press(); r.Press();
        Assert.That(r.Sent, Has.Count.EqualTo(before + 1));
        r.Yes();
        r.Hand.Run(1);
        Assert.That((r.Lit(), r.Claims.Any), Is.EqualTo((false, false)), "the late answer");
    }

    /// <summary>A window that waits for an answer can be left, and what is out does not hold the next one that opens.</summary>
    [GameData]
    [Test]
    public void AWaitingWindowCanBeClosed([ValueSource(nameof(Kinds))] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        r.Press();
        if (phone) { r.Hand.Page.Back(); if (!r.C.IsClosed) r.Hand.Page.Back(); }
        else r.Hand.Pc.CloseAsked();
        for (int i = 0; i < 90 && !r.C.IsClosed; i++) r.Hand.Run(1 / 60.0);
        Assert.That(r.C.IsClosed, Is.True);
    }

    /// <summary>Escape and a phone's Back shut an open panel and leave the page.</summary>
    [GameData]
    [Test]
    public void EscapeShutsThePanelBeforeThePage([ValueSource(nameof(Windows))] Kind kind)
    {
        if (kind >= Kind.Dictionary) Assert.Ignore("a book opens no panel");
        var r = Rig.Of(kind, true);
        if (r.C is LearningQuestController { Native: var lessons }) for (int i = 0; lessons.Complete.Count == 0; i++) lessons.PickRow(i);
        r.Hand.TapFirst(kind switch { Kind.Trophy => "kinds", Kind.Ability => "ability ", Kind.Mastery => "result ", Kind.Lesson => "complete ", _ => "item " });
        Assert.That(r.Hand.Page.PopupName, Is.Not.Null);
        Assert.That(r.C.EscapeKey(), Is.True);
        r.Hand.Run(1);
        Assert.That((r.Hand.Page.PopupName, r.C.IsClosed), Is.EqualTo(((string)null, false)));
        r.C.EscapeKey();
        r.Hand.Run(1);
        Assert.That(r.C.IsClosed, Is.True);
    }

    [GameData]
    [Test]
    public void ARestingWindowCostsNothing([ValueSource(nameof(Windows))] Kind kind, [Values] bool phone) => Rig.Of(kind, phone).Hand.RestsForNothing();

    [GameData]
    [Test]
    public void AGamepadReachesEveryPlace([ValueSource(nameof(Windows))] Kind kind) => Rig.Of(kind, false).Hand.PadReachesAll();

    [GameData]
    [Test]
    public void EveryPartOfThePhonesPageFits([ValueSource(nameof(Windows))] Kind kind, [Values(0, 1, 2)] int screen, [Values(1, 1.5)] double text)
    {
        var r = Rig.Of(kind, true, BoardHand.Screens[screen], text);
        r.Hand.PartsFit("open");
        r.Press();
        r.Hand.PartsFit("waiting");
        r.Yes();
        r.Hand.Run(1);
        r.Hand.PartsFit("taken");
    }

    /// <summary>The whole list of trophies makes the rows on the screen and no others.</summary>
    [GameData]
    [Test]
    public void ALongListMakesOnlyWhatShows([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone);
        var c = (AchieveController)r.C;
        int made = 0;
        var read = c.Native.Read;
        c.Native.Read = a => { made++; return read(a); };
        var all = Enumerable.Range(0, c.Native.Nodes.Count).ToList();
        int most = 0;
        foreach (int tab in all)
        {
            made = 0;
            c.Native.PickTab(tab);
            r.Hand.Run(0.2);
            _ = r.Hand.Pc?.Places;
            most = Math.Max(most, c.Native.Count);
            Assert.That(made, Is.LessThanOrEqualTo(12), $"category {tab} with {c.Native.Count} trophies");
        }
        Assert.That(most, Is.GreaterThan(100));
    }

    /// <summary>A way makes the items of the rewards that show and no others, and each is the last one of the quest that fits the job.</summary>
    [GameData]
    [Test]
    public void AWayMakesOnlyTheItemsThatShow([Values(Kind.Guide, Kind.Package)] Kind kind)
    {
        var r = Rig.Of(kind, false);
        var (rows, path) = r.C is LevelUpGuideController g ? (((LevelUpGuideWindow)r.Hand.Pc).Path, g.Native.Path)
            : (((LevelUpPackageWindow)r.Hand.Pc).Path, ((LevelUpPackageController)r.C).Native.Path);
        r.Hand.Run(0.2);
        _ = r.Hand.Pc.Places;
        int made = path.Rewards.Count(static x => x.Made), show = rows.End - rows.First;
        TestContext.Out.WriteLine($"{made} of {path.Count} made, {show} rows show");
        Assert.That(made, Is.LessThanOrEqualTo(show));
        if (kind != Kind.Guide) return;
        Assert.That(made, Is.LessThan(path.Count / 2));
        var guide = (LevelUpGuideController)r.C;
        var model = r.Hand.Model;
        foreach (int job in new[] { 1, 10, 30, 80, 110 })
        {
            model.Player.JobGroup = job;
            guide.OnQuestUpdated(path[0].Id);      // fills the way anew
            foreach (var x in path.Rewards)
            {
                var fits = guide.Table.Quest(x.Id).Complete.ChoiceRewards.ToArray().LastOrDefault(c => c.ItemId != 0 && model.Tables.Items.Get(c.ItemId)?.IsJobRecommended(job) == true);
                Assert.That(x.Reward?.Item.ItemId ?? 0, Is.EqualTo(fits.ItemId), $"quest {x.Id}, job {job}");
            }
        }
    }

    /// <summary>The guide reads no item file on the game's thread: a row stands without its item until a worker has read it, then the item
    /// shows by itself, once, and the window rests again.</summary>
    [GameData]
    [Test]
    public void TheItemsOfTheGuideAreReadBesideTheGame([Values] bool phone)
    {
        var d = ProgressData.Of;
        var model = new UiModel(new GameTables(d.Packs, "en")) { HasLocalPlayer = true, FeatureEnabledByName = f => LobbyFeatures.IsEnabled(d.Packs, f) };
        (model.Player.Level, model.Player.JobGroup) = (40, 30);
        var c = new LevelUpGuideController { Table = d.Quests, State = QuestShotState.Guides(d.Quests, 40, 60), Rows = LevelUpGuideController.LoadContents(d.Table("recommendcontents"), d.Available) };
        var hand = new ProgressHand(c, model, phone, () => { var h = new LevelUpGuideWindowHost(c); return (h, h.Window); },
            kit => { var page = new PhoneLevelUpGuideWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); });
        c.Native.ShutEvent();
        hand.Run(0.2);
        if (!phone) _ = hand.Pc.Places;
        var items = model.Tables.Items;
        foreach (var r in c.Native.Path.Rewards.Take(9)) Assert.That(r.Reward, Is.Null, $"quest {r.Id}");
        Assert.That(items.FileLoads, Is.Zero, "nothing is read before a frame has passed");
        int moves = 0;
        c.Native.Moved += _ => moves++;
        c.Update();
        Assert.That(SpinWait.SpinUntil(() => { c.Update(); return moves > 0; }, 20000), "the items were read");
        int files = items.FileLoads;
        var shown = c.Native.Path.Rewards.Take(9).ToList();
        foreach (var r in shown)
        {
            var fits = c.Table.Quest(r.Id).Complete.ChoiceRewards.ToArray().LastOrDefault(x => x.ItemId != 0 && items.Get(x.ItemId)?.IsJobRecommended(30) == true);
            Assert.That(r.Reward?.Item.ItemId ?? 0, Is.EqualTo(fits.ItemId), $"quest {r.Id}");
        }
        Assert.That(shown.Count(static r => r.Reward != null), Is.Positive);
        Assert.That(items.FileLoads, Is.EqualTo(files), "the window reads none itself");
        for (int i = 0; i < 50; i++) { c.Update(); Thread.Sleep(1); }
        Assert.That(moves, Is.EqualTo(1), "and rests");
    }

    /// <summary>The caret goes to the edge of a letter nearest the mouse, counted from where the text is drawn, and the two windows with the same
    /// field for a search have its text at the same height.</summary>
    [GameData]
    [Test]
    public void AClickInTheSearchPutsTheCaretAtTheNearestLetter([Values(Kind.Trophy, Kind.Dictionary)] Kind kind)
    {
        var w = Rig.Of(kind, false).Hand.Pc;
        var f = w.Field;
        f.Pens = static s => Enumerable.Range(0, s.Length + 1).Select(static i => i * 10.0).ToArray();
        f.SetText("abcdef");
        f.Update(null);
        double left = f.Field.x + 2, y = f.Field.y + f.Field.height / 2;   // as NativeFieldView draws it
        foreach (var (x, caret) in new[] { (14.0, 10.0), (16, 20), (24, 20), (26, 30) })
        {
            w.MouseMove(left + x, y);
            w.MouseDown(left + x, y);
            w.MouseUp(left + x, y, false);
            f.Update(null);
            Assert.That(f.CaretX, Is.EqualTo(caret), $"a click {x} right of the text's begin");
        }
        Assert.That(GameDictionaryWindow.TextY, Is.EqualTo(AchieveWindow.TextY));
    }

    /// <summary>Opening the dictionary asks for no monster's data, and a later opening has the list of the first.</summary>
    [GameData]
    [Test]
    public void TheDictionaryAsksForAMonstersLevelWhenItShows()
    {
        var d = ProgressData.Of;
        var c = new GameDictionaryController { Words = d.Quests.Words, Meta = d.Meta };
        var hand = new ProgressHand(c, d.Model(60), false, () => { var h = new GameDictionaryWindowHost(c); return (h, h.Window); }, kit => { var page = new PhoneGameDictionaryWindow(kit); return (page, new PhoneGameDictionaryHost(c, page)); });
        var all = c.Entries;
        var sorted = all.OrderBy(static e => e.Type).ThenBy(static e => e.Id).OrderBy(static e => e.Name, StringComparer.Ordinal);
        Assert.That(all.SequenceEqual(sorted), "by name, and of one name in the order of the tables");
        // the data comes only now: a level that was asked for before stays 0
        c.Npcs = d.Npcs;
        var mobs = all.Where(static e => e.Type == 2).ToList();
        foreach (var e in mobs) Assert.That(e.LevelOrGrade, Is.EqualTo(d.Npcs.Find(e.Id) is { Friendly: <= 0 } n ? n.Class : 0), e.ToString());
        Assert.That(mobs.Max(static e => e.LevelOrGrade), Is.GreaterThan(1));
        hand.Switch(true, c.Keep);
        Assert.That(c.Entries, Is.SameAs(all));
        Assert.That(c.Native.Rows, Is.SameAs(all), "all of them without a search are the list itself");
    }

    /// <summary>The rows are there while a finger pulls the list, however far and however fast.</summary>
    [GameData]
    [Test]
    public void TheDictionaryIsNeverEmptyUnderTheFinger([Values(400, 1500, 9000)] int by, [Values(1, 1.5)] double text)
    {
        var r = Rig.Of(Kind.Dictionary, true, null, text);
        var page = (PhoneGameDictionaryWindow)r.Hand.Page;
        r.Hand.DragList(page.List, by, 10);
        r.Hand.DragList(page.List, -by / 2, 10);
        Assert.That(page.List.List.Parts, Has.Count.LessThan(60));
    }

    /// <summary>The rows are there while a finger pulls the list, however far and however fast.</summary>
    [GameData]
    [Test]
    public void ALongListIsNeverEmptyUnderTheFinger([Values(400, 1500, 9000)] int by, [Values(1, 1.5)] double text)
    {
        var r = Rig.Of(Kind.Trophy, true, null, text);
        ((AchieveController)r.C).Native.PickTab(1);
        r.Hand.Run(0.2);
        var page = (PhoneAchieveWindow)r.Hand.Page;
        r.Hand.DragList(page.List, by, 10);
        r.Hand.DragList(page.List, -by / 2, 10);
    }

    /// <summary>A trophy that changes while the last ones are read leaves the finger's place alone.</summary>
    [GameData]
    [Test]
    public void AChangedTrophyLeavesTheSummaryWhereItIs()
    {
        var r = Rig.Of(Kind.Trophy, true, BoardHand.Screens[2]);
        var c = (AchieveController)r.C;
        var page = (PhoneAchieveWindow)r.Hand.Page;
        c.Native.PickTab(0);
        r.Hand.Run(0.2);
        Assert.That(c.Native.OnSummary, Is.True);
        page.List.List.Scroll.Jump(40);
        r.Hand.Run(0.2);
        int at = page.List.List.Scroll.Offset;
        Assert.That(at, Is.GreaterThan(0));
        r.Yes();
        r.Hand.Run(0.2);
        Assert.That(page.List.List.Scroll.Offset, Is.EqualTo(at));
        c.Native.PickTab(2);
        r.Hand.Run(0.2);
        Assert.That(page.List.List.Scroll.Offset, Is.Zero, "another page begins at its top");
    }

    // ---- the abilities' reset, which costs mesos

    [GameData]
    [Test]
    public void AResetIsAskedAboutAndPaidOnce([Values] bool phone)
    {
        var r = Rig.Of(Kind.Ability, phone);
        void Reset() { if (phone) r.Hand.Tap("reset"); else r.Hand.Click(TraitSpot.Reset); }
        var c = (CharacterAbilityController)r.C;
        Reset();
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)), "it asks");
        c.OnMessageBox(null, 1, "OnMesoReset");
        Assert.That(r.Sent, Is.Empty, "no");
        r.Later();
        Reset();
        var told = TraitChange.None;
        var moved = c.Native.Moved;
        c.Native.Moved = what => { told |= what; moved(what); };
        c.OnMessageBox(null, 0, "OnMesoReset");
        Assert.That((told, c.Native.CanReset), Is.EqualTo((TraitChange.Reset, false)), "the button is shown switched off");
        c.OnMessageBox(null, 0, "OnMesoReset");
        r.Hand.Run(1);
        Reset();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((1, 2)), "yes counts once, and nothing is asked while it is out");
        c.Data.Apply(new CharacterAbilityMessage.Loaded([], DateTimeOffset.UtcNow.ToUnixTimeSeconds(), 3), _ => true);
        c.OnLoaded();
        Assert.That((c.Native.AnyLearned, c.Native.Cooling, r.Claims.Any), Is.EqualTo((false, true, false)), "it is done");
    }

    // ---- the level-up guide

    /// <summary>A beginner is asked first, once however often the reward is pressed; no sends nothing, yes sends once.</summary>
    [GameData]
    [Test]
    public void ABeginnerIsAskedBeforeAReward([Values] bool phone)
    {
        var r = Rig.Of(Kind.Guide, phone);
        r.Hand.Model.Player.JobGroup = 1;
        r.Press(); r.Press();
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)), "it asks once");
        r.Boxes[0].Callback(1, r.Boxes[0]);
        Assert.That((r.Sent.Count, r.Lit()), Is.EqualTo((0, true)), "no");
        r.Later();
        r.Press();
        r.Boxes[1].Callback(0, r.Boxes[1]);
        r.Boxes[1].Callback(0, r.Boxes[1]);
        r.Later();
        r.Press();
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((2, 1)), "yes");
        r.Yes();
        r.Boxes[1].Callback(0, r.Boxes[1]);
        Assert.That(r.Sent, Has.Count.EqualTo(1), "it is taken already");
    }

    /// <summary>Shutting the event's box leaves the guide open, and the box stays shut when the window changes its form.</summary>
    [GameData]
    [Test]
    public void TheEventsBoxIsShutAlone()
    {
        var r = Rig.Of(Kind.GuideEvent, false);
        var c = (LevelUpGuideController)r.C;
        Assert.That(c.Native.EventShown, Is.True);
        r.Hand.Click(GuideSpot.BoxClose);
        Assert.That((c.Native.EventShown, c.IsClosed), Is.EqualTo((false, false)));
        r.Hand.Switch(true, r.BeforeSwitch);
        r.Hand.Switch(false, r.BeforeSwitch);
        Assert.That(c.Native.EventShown, Is.False);
    }

    /// <summary>Every goal shows its own contents, a kind that is unticked is left out, and what is pressed opens one page.</summary>
    [GameData]
    [Test]
    public void ALevelShowsItsContents()
    {
        var r = Rig.Of(Kind.Guide, false);
        var v = ((LevelUpGuideController)r.C).Native;
        int most = 0;
        for (int i = -1; i < v.Path.Count; i++)
        {
            v.PickLevel(i);
            Assert.That(v.Chosen, Is.EqualTo(v.LevelOf(i)));
            for (int k = 0; k < LevelUpGuideView.Kinds; k++)
            {
                int all = v.Contents.Count, of = v.Contents.Count(x => x.Kind == k);
                v.PickKind(k);
                Assert.That((v.Contents.Count, v.Contents.Any(x => x.Kind == k)), Is.EqualTo((all - of, false)));
                v.PickKind(k);
                Assert.That(v.Contents, Has.Count.EqualTo(all));
            }
            most = Math.Max(most, v.Contents.Count);
        }
        Assert.That(most, Is.GreaterThan(5));
        int opens = Enumerable.Range(0, v.Contents.Count).First(i => v.Contents[i].Opens);
        v.PickContent(opens);
        Assert.That(r.Opened, Is.EqualTo(1));
    }

    /// <summary>Two rewards at one level: one of them shows as chosen, the last or the one that was pressed.</summary>
    [Test]
    public void OneOfTwoRewardsAtALevelIsChosen()
    {
        var v = new LevelUpPackageView();
        int asked = 0;
        v.Report = (_, _) => { asked++; return null; };
        v.SetPath([.. new[] { 25, 35, 35, 45 }.Select((goal, i) => new PathReward(i + 1, PathState.Locked, goal, "", (Ms2.Ui.Items.ItemInfoSlot)null))], 35);
        v.Choose(35);
        Assert.That(Lit(), Is.EqualTo(new[] { 2 }));
        v.PickLevel(1);
        Assert.That((Lit(), asked, v.Chosen), Is.EqualTo((new[] { 1 }, 1, 35)));
        v.PickLevel(1);
        Assert.That(asked, Is.EqualTo(1), "the chosen one asks nothing");
        v.PickLevel(3);
        v.Choose(25);
        Assert.That(Lit(), Is.EqualTo(new[] { 0 }));

        // a quest was updated: the way is filled anew, with the first reward gone
        v.PickLevel(1);
        v.SetPath(Way((25, 1), (35, 2), (35, 3), (45, 4)), 35);
        Assert.That(Lit(), Is.EqualTo(new[] { 1 }), "the pressed one stays chosen");
        v.SetPath(Way((35, 2), (35, 3), (45, 4)), 35);
        Assert.That(Lit(), Is.EqualTo(new[] { 0 }), "and is known by its reward, wherever it stands");
        var other = new LevelUpPackageView();
        other.Path.KeepPressed(v.Path.Pressed);
        other.SetPath(Way((25, 1), (35, 2), (35, 3), (45, 4)), 35);
        other.Choose(35);
        Assert.That(other.IsChosen(1), Is.True, "the window in its other form shows the same");

        static PathReward[] Way(params (int Goal, int Id)[] all) => [.. all.Select(static x => new PathReward(x.Id, PathState.Locked, x.Goal, "", (Ms2.Ui.Items.ItemInfoSlot)null))];
        int[] Lit() => [.. Enumerable.Range(0, v.Path.Count).Where(v.IsChosen)];
    }

    /// <summary>A reward whose item turned out to be none is known to have none, so that a page draws no empty slot for it.</summary>
    [Test]
    public void ARewardWithoutAnItemIsBareOnceItWasAskedFor()
    {
        var there = new PathReward(1, PathState.Locked, 10, "", static () => null);
        Assert.That(there.Bare, Is.False, "nobody has looked yet");
        _ = there.Reward;
        Assert.That(there.Bare, Is.True);
        Assert.That(new PathReward(1, PathState.Locked, 10, "", (Ms2.Ui.Items.ItemInfoSlot)null).Bare, Is.True);
    }

    /// <summary>The reward that was pressed is the chosen one in the other form of the window too: of two at a level it could be either.</summary>
    [GameData]
    [Test]
    public void ThePressedRewardStaysChosenInTheOtherForm([Values(Kind.Guide, Kind.Package)] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        RewardPath Way() => r.C is LevelUpGuideController g ? g.Native.Path : ((LevelUpPackageController)r.C).Native.Path;
        if (r.C is LevelUpGuideController guide) guide.Native.PickLevel(1); else ((LevelUpPackageController)r.C).Native.PickLevel(1);
        int id = Way()[1].Id;
        Assert.That(Way().Pressed, Is.EqualTo(id));
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((Way().Pressed, Way().IsAt(1, Way()[1].Goal)), Is.EqualTo((id, true)));
    }

    /// <summary>The first row of the phone's way has no reward: it says that the adventure begins, as the other window's mark does, and does not
    /// look like a reward whose slot is missing.</summary>
    [GameData]
    [Test]
    public void TheWayBeginsWithTheAdventure([Values(Kind.Guide, Kind.Package)] Kind kind)
    {
        var page = Rig.Of(kind, true).Hand.Page;
        page.Settle();
        var way = page.Areas.First(a => a.Name == "rewards");
        way.List.Scroll.Jump(0);
        var start = way.Find("goal start");
        Assert.That(start.Texts.Select(t => t.Text), Is.EqualTo(new[] { "s_levelup_guide_1lv", "s_levelup_guide_start" }));
        int slot = way.List.Parts.First(p => p.Kind == PhoneKind.Slot).Box.X;
        Assert.That(start.Texts.Select(t => t.X), Is.All.LessThan(slot + page.Kit.M.Tap / 2), "no empty place before the words");
    }

    /// <summary>A quest that is no longer complete by the time its reward is pressed, which the window has not heard of yet, sends nothing.</summary>
    [GameData]
    [Test]
    public void ARewardThatIsGoneIsNotAskedFor([Values(Kind.Guide, Kind.Package)] Kind kind, [Values] bool phone)
    {
        var r = Rig.Of(kind, phone);
        var way = r.C is LevelUpGuideController g ? g.Native.Path : ((LevelUpPackageController)r.C).Native.Path;
        r.Quests.Reward(way[Enumerable.Range(0, way.Count).First(way.Ready)].Id);
        Assert.That(r.Lit(), Is.True, "it looks as before");
        r.Press();
        Assert.That((r.Sent.Count, r.Claims.Any), Is.EqualTo((0, false)));
        r.Hand.Model.Player.JobGroup = 1;
        r.Later();
        r.Press();
        Assert.That((r.Sent.Count, r.Boxes.Count), Is.EqualTo((0, 0)), "a beginner is not even asked");
    }

    /// <summary>The kinds of contents that were unticked stay so in the other form of the guide.</summary>
    [GameData]
    [Test]
    public void TheKindsOfTheGuideStayChosenInTheOtherForm([Values] bool phone)
    {
        var r = Rig.Of(Kind.Guide, phone);
        var c = (LevelUpGuideController)r.C;
        int kind = c.Native.Contents[0].Kind;
        c.Native.PickKind(kind);
        int left = c.Native.Contents.Count;
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Shows(kind), c.Native.Contents.Count, c.Native.Contents.Any(x => x.Kind == kind)), Is.EqualTo((false, left, false)));
    }

    /// <summary>Whoever answers the beginner's question after the guide was closed gets the reward asked for all the same.</summary>
    [GameData]
    [Test]
    public void TheBeginnersAnswerCountsWithTheGuideClosed([Values] bool phone)
    {
        var r = Rig.Of(Kind.Guide, phone);
        r.Hand.Model.Player.JobGroup = 1;
        r.Press();
        r.C.Close();
        r.Hand.Run(1);
        r.Hand.Close();
        Assert.That((r.C.IsClosed, r.Sent.Count), Is.EqualTo((true, 0)));
        r.Boxes[0].Callback(0, r.Boxes[0]);
        Assert.That(r.Sent, Has.Count.EqualTo(1));
    }

    /// <summary>Another job gets other items: their files too are read beside the game.</summary>
    [GameData]
    [Test]
    public void TheItemsOfAnotherJobAreReadBesideTheGame([Values] bool phone)
    {
        var d = ProgressData.Of;
        var model = new UiModel(new GameTables(d.Packs, "en")) { HasLocalPlayer = true, FeatureEnabledByName = f => LobbyFeatures.IsEnabled(d.Packs, f) };
        (model.Player.Level, model.Player.JobGroup) = (60, 110);
        var c = new LevelUpGuideController { Table = d.Quests, State = QuestShotState.Guides(d.Quests, 60, 60), Rows = LevelUpGuideController.LoadContents(d.Table("recommendcontents"), d.Available) };
        var hand = new ProgressHand(c, model, phone, () => { var h = new LevelUpGuideWindowHost(c); return (h, h.Window); },
            kit => { var page = new PhoneLevelUpGuideWindow(kit); c.Native = page.View; return (page, new PhoneProgressHost(c, page, () => { if (c.Native == page.View) c.Native = null; })); });
        var items = model.Tables.Items;
        Read();
        hand.Close();
        model.Player.JobGroup = 10;
        hand.Reopen(phone);
        int files = items.FileLoads;
        foreach (var r in c.Native.Path.Rewards) _ = r.Reward;
        Assert.That(items.FileLoads, Is.EqualTo(files), "the window reads none itself");
        Read();
        foreach (var r in c.Native.Path.Rewards)
        {
            var fits = c.Table.Quest(r.Id).Complete.ChoiceRewards.ToArray().LastOrDefault(x => x.ItemId != 0 && items.Get(x.ItemId)?.IsJobRecommended(10) == true);
            Assert.That(r.Reward?.Item.ItemId ?? 0, Is.EqualTo(fits.ItemId), $"quest {r.Id}");
        }

        void Read()
        {
            Assert.That(SpinWait.SpinUntil(() => { c.Update(); return c.Native.Path.Rewards.Count(static r => r.Reward == null) == 0; }, 60000), "the items were read");
        }
    }

    // ---- the level up package

    /// <summary>A level without a box shows no items of the one before.</summary>
    [GameData]
    [Test]
    public void ALevelWithoutABoxShowsNoItems([Values] bool phone)
    {
        var r = Rig.Of(Kind.Package, phone);
        var c = (LevelUpPackageController)r.C;
        var v = c.Native;
        v.PickLevel(0);
        v.SetBox("a box", [v.Path[0].Reward]);
        c.OnCallback("onLevelSelect", [v.Path[0].Goal - 1]);
        Assert.That((v.Items.Count, v.NoBox), Is.EqualTo((0, true)));
    }

    /// <summary>The event's boxes name what is in them apart from their function's words, where the original does not look: its places stay
    /// empty for each of them. Our window shows what the player gets.</summary>
    [GameData]
    [Test]
    public void AChosenLevelShowsWhatIsInItsBox([Values] bool phone)
    {
        var r = Rig.Of(Kind.Package, phone);
        var c = (LevelUpPackageController)r.C;
        var v = c.Native;
        int boxes = 0;
        for (int i = 0; i < v.Path.Count; i++)
        {
            var box = c.Model.Tables.Items.Get(v.Path[i].Reward.Item.ItemId);
            if (box.FunctionArgs.Count > 0) continue;
            boxes++;
            v.PickLevel(i);
            var drops = new List<ItemDropEntry>();
            c.Model.Tables.IndividualDrops.GetBoxItems(c.Model.Tables.Items, box.OpenItemBoxId, c.Model.Player.JobGroup, c.Model.Player.Gender, true, drops);
            Assert.That(drops, Is.Not.Empty);
            Assert.That(v.Items.Select(s => (s.Item.ItemId, (int)s.Item.Count)), Is.EqualTo(drops.Select(d => (d.ItemId, d.Count))));
            Assert.That((v.NoBox, v.BoxTitle.Length > 0, v.Items.Count <= LevelUpPackageWindow.Slots), Is.EqualTo((false, true, true)));
        }
        Assert.That(boxes, Is.Positive);
    }

    // ---- the learning quests

    /// <summary>A chapter opens and shuts by itself, a quest shows its own page, and a window in another form keeps what is open.</summary>
    [GameData]
    [Test]
    public void AChapterOpensAndAQuestShowsItsLesson([Values] bool phone)
    {
        var r = Rig.Of(Kind.Lesson, phone);
        var c = (LearningQuestController)r.C;
        void Row(int row) { if (phone) r.Hand.Tap("row " + row); else r.Hand.Click(LearningSpot.Row, row); r.Later(); }
        var v = c.Native;
        int chosen = v.Row;
        Assert.That((v.Chapters.Count(x => x.Open), v.Rows[chosen].Quest >= 0, v.Video.Length > 0), Is.EqualTo((1, true, true)));
        int open = v.Rows[chosen].Chapter;
        Row(v.Rows.ToList().IndexOf(new(open, -1)));
        Assert.That((v.Chapters.Any(x => x.Open), v.Rows.Count), Is.EqualTo((false, v.Chapters.Count)), "all are shut");
        string title = v.Title;
        for (int i = 0; i < v.Chapters.Count; i++)
        {
            int row = v.Rows.ToList().IndexOf(new(i, -1));
            v.PickRow(row);
            Assert.That(v.Chapters[i].Open, Is.True);
            if (v.Chapters[i].Quests.Count == 0) continue;
            v.PickRow(row + 1);
            Assert.That((v.Row, v.Rows[v.Row]), Is.EqualTo((row + 1, new LearningRow(i, 0))));
        }
        Assert.That(r.Sent, Is.Empty);
        int rows = v.Rows.Count;
        long id = v.IdOf(v.Row);
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Rows.Count, c.Native.IdOf(c.Native.Row)), Is.EqualTo((rows, id)), "the other form shows the same");
    }

    // ---- the dictionary

    /// <summary>Each tab lists its own, the search narrows it, an entry shows what it is, and the other form of the window shows the same.</summary>
    [GameData]
    [Test]
    public void TheDictionaryListsAndTells([Values] bool phone)
    {
        var r = Rig.Of(Kind.Dictionary, phone);
        var c = (GameDictionaryController)r.C;
        void Tab(int tab) { if (phone) r.Hand.Tap("tab " + tab); else r.Hand.Click(DictionarySpot.Tab, tab); r.Later(); }
        void Row(int row) { if (phone) r.Hand.Tap("entry " + row); else r.Hand.Click(DictionarySpot.Row, row); r.Later(); }
        Assert.That(c.Native.Rows, Is.EqualTo(c.Entries));
        Assert.That(c.Native.Rows, Has.Count.GreaterThan(100));
        for (int tab = 1; tab < GameDictionaryView.Tabs; tab++)
        {
            Tab(tab);
            Assert.That((c.Native.Tab, c.Native.Detail, c.Native.Row), Is.EqualTo((tab, (DictionaryDetail)null, -1)));
            Assert.That(c.Native.Rows, Is.EqualTo(c.Entries.Where(e => e.Type == tab)));
            Row(1);
            var d = c.Native.Detail;
            Assert.That((d.Entry, d.Icon.Length > 0), Is.EqualTo((c.Native.Rows[1], true)));
            Assert.That(d.Item != null, Is.EqualTo(tab == 3));
            if (d.Item == null) Assert.That(d.Content, Is.Not.Empty);
            else Assert.That((d.Item.Name, d.Item.Title + d.Item.Facts), Is.EqualTo((d.Entry.Name, d.Item.Title + d.Item.Facts)));
        }
        var chosen = c.Native.Detail.Entry;
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Tab, c.Native.Detail?.Entry, c.Native.Rows[c.Native.Row]), Is.EqualTo((3, chosen, chosen)));
        c.Native.SetSearch(chosen.Name[..2]);
        c.Native.PickSearch();
        Assert.That(c.Native.Rows, Is.Not.Empty);
        Assert.That(c.Native.Rows.All(e => e.Name.Contains(chosen.Name[..2], StringComparison.OrdinalIgnoreCase)));
        Assert.That((c.Native.Detail, c.Native.Notice), Is.EqualTo(((DictionaryDetail)null, "$s_gamedictionary_notice_default")));
        c.Native.SetSearch("\u0001");
        Assert.That(c.EnterKey(), Is.True);
        c.Native.PickSearch();
        Assert.That((c.Native.Rows.Count, c.Native.Notice), Is.EqualTo((0, "$s_gamedictionary_notice_no_result")));
    }

    /// <summary>The list of a phone is that of what stands in the search once its field was left, and only then is it sought again.</summary>
    [GameData]
    [Test]
    public void LeavingTheSearchListsWhatStandsInIt()
    {
        var r = Rig.Of(Kind.Dictionary, true);
        var c = (GameDictionaryController)r.C;
        var v = c.Native;
        int all = v.Rows.Count;
        string name = v.Rows[5].Name;
        r.Hand.Tap("search");
        Assert.That(v.Line.Focused, Is.True);
        v.Line.SetText(name);
        v.Line.Focus(false);
        r.Later();
        int found = v.Rows.Count;
        Assert.That((found > 0, found < all), Is.EqualTo((true, true)));

        // emptied while it is being written in
        r.Hand.Tap("search");
        r.Later();
        r.Hand.Tap("clear search");
        v.Line.Focus(false);
        r.Later();
        Assert.That((v.Search, v.Rows.Count), Is.EqualTo(("", all)), "an empty search lists everything");

        // a tab lists what fits the text already
        r.Hand.Tap("search");
        v.Line.SetText(name);
        r.Hand.Tap("tab " + v.Rows[5].Type);
        v.PickRow(0);
        var (filled, told) = (v.Filled, v.Detail);
        Assert.That(told, Is.Not.Null);
        v.Line.Focus(false);
        r.Later();
        Assert.That((v.Filled, v.Detail), Is.EqualTo((filled, told)), "and the chosen entry stays");
    }

    /// <summary>What was searched for, and the list it left, stay in the other form of the window.</summary>
    [GameData]
    [Test]
    public void TheSearchStaysInTheOtherForm([Values] bool phone)
    {
        var r = Rig.Of(Kind.Dictionary, phone);
        var c = (GameDictionaryController)r.C;
        string word = c.Native.Rows[5].Name;
        int all = c.Native.Rows.Count;
        c.Native.SetSearch(word);
        c.Native.PickSearch();
        int found = c.Native.Rows.Count;
        Assert.That(found, Is.LessThan(all));
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Search, c.Native.Rows.Count), Is.EqualTo((word, found)));
        c.Native.SetSearch("\u0001");
        r.Hand.Switch(phone, r.BeforeSwitch);
        Assert.That((c.Native.Search, c.Native.Rows.Count), Is.EqualTo(("\u0001", 0)), "written, but not searched for yet");
    }

    // ---- the fishing book

    /// <summary>A fish caught for the first time is marked, with its habitat, until the book is closed.</summary>
    [GameData]
    [Test]
    public void AFirstCatchIsMarkedUntilTheBookCloses([Values] bool phone)
    {
        var r = Rig.Of(Kind.Fishing, phone);
        var c = (FishingBookController)r.C;
        c.Native.PickTab(1);
        Assert.That((c.Native.Fish.Any(f => f.New), c.Native.News.Any(n => n)), Is.EqualTo((false, false)));
        uint fish = c.Native.Fish.First(f => !f.Known).Id;
        c.Data.Apply(new FishingMessage.Result(fish, 50, true, false, new FishingMessage.Record(fish, 1, 0, 50)), true);
        c.RefreshCurrentTab();
        Assert.That(c.Native.Fish.Where(f => f.New).Select(f => f.Id), Does.Contain(fish));
        Assert.That(c.Native.News, Is.EqualTo(new[] { false, true, false, false }));
        r.C.Close();
        r.Hand.Close();
        r.Hand.Reopen(phone);
        c.Native.PickTab(1);
        Assert.That((c.Native.Fish.Any(f => f.New), c.Native.News.Any(n => n), c.Native.Fish.First(f => f.Id == fish).Known), Is.EqualTo((false, false, true)));
    }

    /// <summary>A fish beyond the first page that was chosen on a phone shows on its own page of the window.</summary>
    [GameData]
    [Test]
    public void TheWindowOpensAtThePageOfTheChosenFish()
    {
        var r = Rig.Of(Kind.Fishing, true);
        var c = (FishingBookController)r.C;
        int tab = Enumerable.Range(0, FishingBookView.Tabs).First(t => c.SortedIds(t).Count > FishingBookController.PageSize);
        c.Native.PickTab(tab);
        uint fish = c.SortedIds(tab)[FishingBookController.PageSize + 2];
        c.Native.PickFish(fish);
        r.Hand.Switch(false, r.BeforeSwitch);
        Assert.That((c.Native.Tab, c.Page, c.Native.Place, c.Native.At(2).Id, c.Native.Detail.Id), Is.EqualTo((tab, 1, 2, fish, fish)));
    }

    /// <summary>A catch while the book is open is counted for the fish that shows, whose text stays where it was scrolled to.</summary>
    [GameData]
    [Test]
    public void ACatchIsCountedInTheOpenBook([Values] bool phone)
    {
        var r = Rig.Of(Kind.Fishing, phone, new PhoneScreen(1280, 720, 480));
        var c = (FishingBookController)r.C;
        var page = r.Hand.Page as PhoneFishingBookWindow;
        var bar = page?.Page.List.Scroll;
        // on a phone one whose text is longer than its page
        var known = c.Native.Fish.First(f =>
        {
            if (!f.Known) return false;
            c.Native.PickFish(f.Id);
            page?.Settle();
            return page == null || bar.Max >= 20;
        });
        var before = c.Native.Detail;
        bar?.Jump(20);
        int at = bar?.Offset ?? 0;
        c.Data.Apply(new FishingMessage.Result(known.Id, 999, true, false, new FishingMessage.Record(known.Id, 12345, 3, 999)), true);
        c.RefreshCurrentTab();
        page?.Settle();
        Assert.That(c.Native.Detail.Total, Does.Contain("12").And.Contain("345"));
        Assert.That((c.Native.Detail.Id, c.Native.Detail.Total == before.Total), Is.EqualTo((known.Id, false)));
        Assert.That(bar?.Offset ?? 0, Is.EqualTo(at), "its text stays where it is");
        if (phone) Assert.That(at, Is.Positive, "there was something to scroll");
    }

    /// <summary>A finger has no tooltip: the gauge of the page tells how far the mastery is, but not at the last grade, which has no end.</summary>
    [GameData]
    [Test]
    public void ThePageTellsHowFarTheMasteryIs()
    {
        var r = Rig.Of(Kind.Fishing, true);
        var c = (FishingBookController)r.C;
        r.Hand.Model.Player.FishingMastery = 5;
        c.SetFisher();
        var f = c.Native.Fisher;
        Assert.That((f.Now, f.Last), Is.EqualTo((5u, false)));
        Assert.That(r.Hand.Part("far mastery").Texts[0].Text, Does.EndWith("5 / " + f.Whole));
        r.Hand.Model.Player.FishingMastery = 2_000_000_000;
        c.SetFisher();
        Assert.That(c.Native.Fisher.Last, Is.True);
        Assert.That(r.Hand.Part("far mastery").Texts[0].Text, Does.Not.Contain(" / "));
    }

    /// <summary>The pages hold every fish of a habitat once, a fish shows what the movie would tell, and the other form shows the same.</summary>
    [GameData]
    [Test]
    public void TheFishingBookShowsEveryFish([Values] bool phone)
    {
        var r = Rig.Of(Kind.Fishing, phone);
        var c = (FishingBookController)r.C;
        void Tab(int tab) { if (phone) r.Hand.Tap("tab " + tab); else r.Hand.Click(FishingSpot.Tab, tab); r.Later(); }
        for (int tab = 0; tab < FishingBookView.Tabs; tab++)
        {
            Tab(tab);
            var ids = c.SortedIds(tab);
            Assert.That(c.Native.Fish.Select(f => f.Id), Is.EqualTo(ids));
            Assert.That(ids, Is.Not.Empty);
            Assert.That(c.Native.Detail.Id, Is.EqualTo(ids[0]), "another habitat shows its first fish");
            if (phone) { r.Hand.Tap("fish " + ids[0]); r.Later(); Assert.That(c.Native.Detail.Id, Is.EqualTo(ids[0])); continue; }
            var seen = new List<uint>();
            while (true)
            {
                for (int i = 0; i < FishingBookController.PageSize && c.Native.At(i) is { } fish; i++) seen.Add(fish.Id);
                r.Hand.Click(FishingSpot.Fish, 1);
                r.Later();
                Assert.That(c.Native.Detail.Id, Is.EqualTo(seen[c.Page * FishingBookController.PageSize + 1]));
                if (!c.Native.CanTurn(1)) break;
                var tiles = ((FishingBookWindow)r.Hand.Pc).Tiles;
                int drawn = tiles.Version;
                r.Hand.Click(FishingSpot.After);
                r.Later();
                Assert.That(tiles.Version, Is.Not.EqualTo(drawn), "another page has its fish drawn");
                Assert.That((c.Native.Place, c.Native.Detail.Id), Is.EqualTo((0, c.Native.At(0).Id)), "another page shows its first fish");
            }
            Assert.That(seen, Is.EqualTo(ids));
        }
        var known = c.Native.Fish.First(f => f.Known);
        c.Native.PickFish(known.Id);
        var d = c.Native.Detail;
        Assert.That((d.Known, d.Name.Length > 0, d.Total.Length > 0, d.Big.Length > 0, d.Best.Length > 0), Is.EqualTo((true, true, true, true, true)));
        r.Hand.Switch(!phone, r.BeforeSwitch);
        Assert.That((c.Native.Tab, c.Native.Detail.Id), Is.EqualTo((3, known.Id)));
        Assert.That(c.Native.GaugeTip()["text"], Is.Not.Empty);
    }

    /// <summary>Every entry has a sign and something to say.</summary>
    [GameData]
    [Test]
    public void EveryEntryTellsSomething()
    {
        var r = Rig.Of(Kind.Dictionary, false);
        var c = (GameDictionaryController)r.C;
        var silent = new List<string>();
        foreach (var e in c.Entries.Where((_, i) => i % 7 == 0))
        {
            // a name can be left of one that has no data any more: only that shows, as in the movie
            if (e.Type == 3 ? r.Hand.Model.Tables.Items.Get(e.Id) == null : c.Npcs.Find(e.Id) == null) continue;
            c.OnCallback("OnItemChange", [e.Id, e.Type, e.Name, e.LevelOrGrade]);
            if (c.Native.Detail is not { } d || d.Entry != e || (d.Item == null ? d.Content.Length == 0 : d.Item.Name.Length == 0)) silent.Add(e.ToString());
        }
        Assert.That(silent, Is.Empty);
    }

    /// <summary>More abilities learned than there are points: none are left, and a press says so.</summary>
    [GameData]
    [Test]
    public void MoreAbilitiesThanPointsLeaveNone([Values] bool phone)
    {
        var r = Rig.Of(Kind.Ability, phone);
        var c = (CharacterAbilityController)r.C;
        c.Data.Apply(new CharacterAbilityMessage.Loaded([.. c.Table.Abilities.Select(a => a.Id).Skip(1)], 0, 0), _ => true);
        c.OnLoaded();
        Assert.That(c.Native.Points, Does.Not.Contain("42949").And.Contain("0"));
        c.OnCallback("onAddButton", [(double)c.Table.Abilities[0].Id]);
        Assert.That((r.Boxes.Count, r.Sent.Count), Is.EqualTo((1, 0)));
    }

    /// <summary>The phone's page shows what the window shows: an ability above the player's level is locked, learned or not, and the button
    /// that only tells how long to wait is not the golden one.</summary>
    [GameData]
    [Test]
    public void ThePhoneShowsALockedAbilityAndTheWaitAsTheWindowDoes()
    {
        var r = Rig.Of(Kind.Ability, true);
        var c = (CharacterAbilityController)r.C;
        Assert.That(r.Hand.Part("reset").Look, Is.EqualTo(PhoneLook.Yellow));
        c.Model.Player.Level = 53;
        c.ServerTime = static () => 1_000_000;
        c.Data.Apply(new CharacterAbilityMessage.Loaded([.. c.Table.Abilities.Select(a => a.Id)], 1_000_000 - 60, 3), _ => true);
        c.OnLoaded();
        foreach (var a in c.Table.Abilities)
            Assert.That(r.Hand.Part("ability " + a.Id).Look, Is.EqualTo(a.RequireLevel > 53 ? PhoneLook.Cell : PhoneLook.CardOn), "level " + a.RequireLevel);
        Assert.That((c.Native.Cooling, r.Hand.Part("reset").Look), Is.EqualTo((true, PhoneLook.Grey)));
    }

    /// <summary>A window that is kept and opens for a character without the abilities shows none of the last one's.</summary>
    [GameData]
    [Test]
    public void AbilitiesThatAreShutShowNoRows([Values] bool phone)
    {
        var r = Rig.Of(Kind.Ability, phone);
        var c = (CharacterAbilityController)r.C;
        Assert.That(c.Native.Kinds, Is.Not.Empty);
        c.IsQuestRewarded = static _ => false;
        c.OnLoadComplete();
        Assert.That(c.Native.Kinds, Is.Empty);
    }

    // ---- what the windows have room for

    [GameData]
    [Test]
    public void EveryAbilityHasItsPlace()
    {
        var d = ProgressData.Of;
        var table = CharacterAbilityTable.Load(d.Table("characterabilitycategory"), d.Table("characterability"), d.Available, key => d.Tables.Common(key));
        Assert.That(table.Categories, Has.Count.LessThanOrEqualTo(CharacterAbilityWindow.MostKinds));
        Assert.That(table.Categories.Select(k => k.Abilities.Count).DefaultIfEmpty().Max(), Is.LessThanOrEqualTo(CharacterAbilityWindow.MostInRow));
    }

    [GameData]
    [Test]
    public void EveryRecipeFitsItsPage()
    {
        var d = ProgressData.Of;
        var over = Enumerable.Range(0, 12).SelectMany(d.Tables.MasteryRecipes.Recipes).Where(r => Math.Max(r.Ingredients.Count, r.Rewards.Count) > MasteryWindow.MostSlots).Select(r => $"recipe {r.Id}: {r.Ingredients.Count} {r.Rewards.Count}").ToList();
        var scrolls = d.Tables.EnchantScrolls;
        int runes = 0;
        for (int type = 0; type < 12; type++)
            for (int slot = 0; slot < 32; slot++)
                for (int rank = 0; rank < 8; rank++)
                {
                    var found = scrolls.FindRecipes(type, slot, rank);
                    runes += found.Count;
                    over.AddRange(found.Where(r => Math.Max(r.Ingredients.Count, r.Rewards.Count + 1) > MasteryWindow.MostSlots).Select(r => $"rune {r.Id}: {r.Ingredients.Count} {r.Rewards.Count + 1}"));
                }
        Assert.That(over, Is.Empty);
        Assert.That(runes, Is.EqualTo(scrolls.RecipeCount), "each rune was looked at");
    }

    [GameData]
    [Test]
    public void EveryRuneRecipeHasTheNameOfTheData()
    {
        var d = ProgressData.Of;
        var scrolls = d.Tables.EnchantScrolls;
        var recipes = Enumerable.Range(0, 12).SelectMany(type => Enumerable.Range(0, 32).SelectMany(slot => Enumerable.Range(0, 8).SelectMany(rank => scrolls.FindRecipes(type, slot, rank)))).ToList();
        if (recipes.Count == 0) Assert.Ignore("the data has no recipe of a rune");
        Assert.That(recipes.Where(r => d.Tables.StringTableText(0x35, r.Id).Length == 0).Select(r => r.Id), Is.Empty);
    }

    /// <summary>The client opens a numbered table by the name table/string.xml gives it (CStringTable::Load).</summary>
    [GameData]
    [Test]
    public void ANumberedTextTableIsTheClientsFile()
    {
        var d = ProgressData.Of;
        var names = d.Table("string").Root.Elements("key").ToDictionary(k => (int)k.Attribute("id"), k => ((string)k.Attribute("name")).ToLowerInvariant());
        Assert.That(names.Keys.Where(n => GameTables.StringTableFile(n) is { } f && f != names[n]).Select(n => $"{n}: {names[n]}"), Is.Empty);
        // the jobs, the arcade games, the guild championship's ranks, the runes, the limits of a dungeon
        foreach (int n in new[] { 6, 0x21, 0x2d, 0x35, 0x4c }) Assert.That(GameTables.StringTableFile(n), Is.EqualTo(names[n]));
    }

    [TestCase(20)]
    [TestCase(26.5)]
    public void ANameOfOneLineKeepsItsLowerEdgeAtALargerText(double height)
    {
        Assert.That(MasteryWindow.NameDownAt(height, 1), Is.EqualTo(MasteryWindow.NameDown));
        foreach (double grown in new[] { 1.25, 1.5, 2 })
            Assert.That(MasteryWindow.NameDownAt(height * grown, grown) + height * grown, Is.EqualTo(MasteryWindow.NameDown + height).Within(1e-9));
    }

    // ---- the trophies' box of kinds

    [GameData]
    [Test]
    public void TheBoxOfKindsClosesBeforeTheWindow([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone);
        var c = (AchieveController)r.C;
        int filled = c.Native.Filled;
        if (phone) r.Hand.Tap("kinds"); else r.Hand.Click(AchieveSpot.Kinds);
        Assert.That(c.Native.KindsOpen, Is.True);
        c.Native.TickAll();
        if (!c.Native.CanSetKinds) { c.Native.SetKinds(); Assert.That(c.Native.KindsOpen, Is.True, "without a kind there is nothing to show"); }
        if (phone) r.Hand.Page.Back(); else Assert.That(r.Hand.Pc.Back(), Is.True);
        Assert.That((c.Native.KindsOpen, c.IsClosed, c.Native.Filled), Is.EqualTo((false, false, filled)), "the box alone, and nothing is chosen");
    }

    /// <summary>The trophy window's extra button, which a server may hand over: it is not there without one, it stands in both windows with one, and a press on a lit one is the server's.</summary>
    [GameData]
    [Test]
    public void TheManyButtonIsThereOnlyWhenGiven([Values] bool phone, [Values(0, 1, 2)] int size)
    {
        var r = Rig.Of(Kind.Trophy, phone, BoardHand.Screens[size], size == 2 ? 1.5 : 1);
        var c = (AchieveController)r.C;
        bool ready = false;
        int pressed = 0;
        Assert.That(c.Native.ManyShown, Is.False);
        if (phone) Assert.That(r.Hand.Has("many"), Is.False); else Assert.That(r.Hand.Pc.PlaceOf(new((int)AchieveSpot.Many, 0)), Is.Null);
        c.Many = new AchieveMany { Text = "Claim all", Ready = () => ready, Press = () => pressed++ };
        r.Hand.Run(0.2);
        Assert.That(c.Native.ManyShown, Is.True);
        if (phone)
        {
            Assert.That(r.Hand.Has("many"), Is.True);
            r.Hand.PartsFit("the many button");
            Assert.That(r.Hand.Part("many").Box.H, Is.GreaterThanOrEqualTo(((PhoneAchieveWindow)r.Hand.Page).M.Tap));
        }
        else Assert.That(r.Hand.Lit(AchieveSpot.Many), Is.False, "nothing waits");
        if (phone) r.Hand.Tap("many"); else r.Hand.Click(AchieveSpot.Many);
        Assert.That(pressed, Is.EqualTo(0), "an unlit button asks for nothing");
        ready = true;
        c.Native.ManyChanged();
        r.Hand.Run(0.2);
        if (!phone) Assert.That(r.Hand.Lit(AchieveSpot.Many), Is.True);
        r.Later();
        if (phone) r.Hand.Tap("many"); else r.Hand.Click(AchieveSpot.Many);
        Assert.That(pressed, Is.EqualTo(1));
        c.Many = null;
        r.Hand.Run(0.2);
        Assert.That(c.Native.ManyShown, Is.False);
        if (phone) Assert.That(r.Hand.Has("many"), Is.False);
    }

    /// <summary>One press can bring thousands of answers together: the summary is made once for a frame's, and each trophy's wait ends.</summary>
    [GameData]
    [Test]
    public void ManyAnswersInOneFrameFillTheSummaryOnce()
    {
        var r = Rig.Of(Kind.Trophy, false);
        var c = (AchieveController)r.C;
        c.Native.PickTab(0);
        r.Hand.Run(0.1);
        Assert.That(c.Native.OnSummary, Is.True);
        int[] ids = c.RewardsWaiting(8, 50);
        Assert.That(ids, Has.Length.EqualTo(50));
        foreach (int id in ids) c.claims.Begin(id);
        int pages = 0;
        c.Native.Moved += change => { if ((change & AchieveChange.Page) != 0) pages++; };
        foreach (int id in ids)
        {
            var a = c.Book.Find(id);
            c.Book.Apply(new AchieveMessage.Update(id, new(3, 0, a.Data.MaxGrade, a.Data.MaxGrade + 1, false, 1, new Dictionary<int, long> { [a.Data.MaxGrade] = 1_700_000_000 })));
        }
        c.Process();
        Assert.That((pages, ids.Count(c.claims.Out), c.RewardsWaiting(8, int.MaxValue).Intersect(ids).Count()), Is.EqualTo((1, 0, 0)));
    }

    /// <summary>The global client's box has more kinds and is taller; its rows stand over its buttons, and on the smallest phone it fits.</summary>
    [GameData]
    [Test]
    public void TheBoxHasTheKindsOfItsClient([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone, BoardHand.Screens[0]);
        var v = ((AchieveController)r.C).Native;
        Assert.That(v.Global, Is.EqualTo(ProgressData.Of.Tables.Global));
        Assert.That(v.KindRows, Is.EqualTo(v.Global ? new[] { 1, 2, 3, 4, 5, 6, 7, 9, 8, 10, 11, 12, 13 } : new[] { 1, 2, 3, 4, 5, 6, 7, 9, 13 }));
        string words = System.Text.Encoding.UTF8.GetString(ProgressData.Of.Packs.Read("Xml", "string/en/korflash.xml"));
        Assert.That(v.KindRows.Select(AchieveView.KindLabel).Where(k => !words.Contains($"\"{k}\"", StringComparison.Ordinal)), Is.Empty, "each kind has a name");
        if (phone)
        {
            r.Hand.Tap("kinds");
            foreach (int k in v.KindRows) Assert.That(r.Hand.Has("kind " + k), Is.True, $"kind {k}");
            r.Hand.PartsFit("the box of kinds");
            return;
        }
        r.Hand.Click(AchieveSpot.Kinds);
        var w = r.Hand.Pc;
        var ticks = Enumerable.Range(0, v.KindRows.Length).Select(i => w.PlaceOf(new((int)AchieveSpot.Tick, i)).Value).ToList();
        var ok = w.PlaceOf(new((int)AchieveSpot.Ok, 0)).Value;
        Assert.That(ok.Y, Is.GreaterThanOrEqualTo(ticks[^1].Y + AchieveWindow.TickHeight));
        Assert.That(ok.Y + 42, Is.LessThan(AchieveWindow.BoxY + AchieveWindow.BoxHeight(v.KindRows.Length)));
        Assert.That(AchieveWindow.BoxHeight(v.KindRows.Length), Is.EqualTo(v.Global ? 523 : 407));
    }

    // ---- the words of the adventure level

    /// <summary>The level is written as every level is on the global client, and as "Lv. 24" on the other.</summary>
    [GameData]
    [Test]
    public void TheAdventureLevelIsWrittenAsItsClientDoes([Values] bool phone)
    {
        var r = Rig.Of(Kind.Adventure, phone);
        var tables = ProgressData.Of.Tables;
        string line = tables.Global ? ClientFormat.Format(tables.Common("s_adventure_level_level"), 24u) : "Lv. 24";
        Assert.That(((AdventureLevelController)r.C).Native.LevelLine, Is.EqualTo(line));
        if (phone) Assert.That(r.Hand.Says().Split('\n'), Does.Contain(line));
    }

    [GameData]
    [Test]
    public void AMissionsButtonHasTheWordOfTheMovie([Values] bool phone)
    {
        var r = Rig.Of(Kind.AdventureMission, phone);
        const string key = "$s_common_receive";
        if (!phone) { Assert.That(r.Hand.Pc.PadWord(new((int)AdventureSpot.Claim, 0)), Is.EqualTo(key)); return; }
        var v = ((AdventureLevelController)r.C).Native;
        Assert.That(r.Hand.Part("claim " + v.Missions.First(m => m.Ready && !m.Taken).Id).Texts[0].Text, Does.StartWith("s_common_re"), "the key, cut to the button");
    }

    // ---- the links of a description

    /// <summary>A trophy's description with a link in it: written without its tags, and a press on the link goes where it leads.</summary>
    [GameData]
    [Test]
    public void ALinkOfADescriptionIsFollowed([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone, BoardHand.Screens[0]);
        var v = ((AchieveController)r.C).Native;
        int row = -1;
        for (int tab = 1; tab < v.Nodes.Count && row < 0; tab++)
        {
            v.PickTab(tab);
            r.Hand.Run(0.1);
            row = Enumerable.Range(0, v.Count).FirstOrDefault(i => v.RowOf(i).Links.Count > 0, -1);
        }
        if (row < 0) Assert.Ignore("no trophy of this data has a link");
        var it = v.RowOf(row);
        Assert.That(it.Plain, Does.Not.Contain('<').And.Contain(it.Links[0].Name));
        var followed = new List<string>();
        v.Follow = followed.Add;
        if (phone)
        {
            var list = ((PhoneAchieveWindow)r.Hand.Page).List.List;
            for (int y = 0; y < list.Content && !r.Hand.Has("trophy " + it.Id); y += list.View.H / 2) { list.Scroll.MoveTo(y); r.Hand.Run(0.5); }
            r.Hand.Tap("trophy " + it.Id);
            r.Hand.Run(0.5);
            r.Hand.PartsFit("the details with a link");
            r.Hand.Tap("link " + it.Id + " 0");
        }
        else
        {
            var w = (AchieveWindow)r.Hand.Pc;
            w.LinksOf = i => i == row ? [new(it.Links[0].Address, 100, 30, 60, 14)] : [];
            w.List.Bar.MoveTo((int)w.List.Top(row));
            w.MarkAll();
            r.Hand.Click(AchieveSpot.Link, row * AchieveWindow.InRow);
        }
        Assert.That(followed, Is.EqualTo(new[] { it.Links[0].Address }));
    }

    // ---- where the movies put things

    /// <summary>A rune for another job has a line more, and what comes of it stands higher.</summary>
    [Test]
    public void TheResultOfARuneMovesWithItsLine()
    {
        Assert.That(MasteryWindow.ResultY(new() { Kind = MasteryPageKind.Rune }), Is.EqualTo(426));
        Assert.That(MasteryWindow.ResultY(new() { Kind = MasteryPageKind.Rune, OtherJob = true }), Is.EqualTo(395));
    }


    /// <summary>The thumb of a list that scrolls is half its track, however long the list is.</summary>
    [GameData]
    [Test]
    public void AThumbIsHalfItsTrack([Values(Kind.Trophy, Kind.Daily, Kind.Mastery)] Kind kind)
    {
        var w = Rig.Of(kind, false).Hand.Pc;
        var bars = w.Lists.Where(l => !l.Hidden && l.Bar.Track > 0).Select(l => l.Bar).ToList();
        Assert.That(bars, Is.Not.Empty);
        foreach (int rows in new[] { 1000, 100000 })
            foreach (var bar in bars)
            {
                bar.SetRows(rows, 999);
                Assert.That(bar.ThumbHeight, Is.EqualTo(bar.Track / 2).Within(1e-9), $"{rows} rows");
            }
    }

    /// <summary>The colours of a reward stand before its words, on the phone's page too; there each is the one that covers the other.</summary>
    [GameData]
    [Test]
    public void TheColoursOfARewardStandBeforeItsWords([Values] bool phone)
    {
        var r = Rig.Of(Kind.Trophy, phone);
        var c = (AchieveController)r.C;
        var v = c.Native;
        // the row shows the reward of the grade that is next: each trophy that gives a colour stands at that grade
        var palettes = ProgressData.Of.Tables.ColorPalettes;
        var gives = palettes.Ids.SelectMany(palettes.Rows).Where(p => p.AchieveId > 0).Select(p => (p.AchieveId, p.AchieveGrade)).Distinct()
            .Where(p => c.Book.Find(p.AchieveId)?.Data?.Grade(p.AchieveGrade)?.Reward is { Type: 8 }).ToList();
        if (gives.Count == 0) Assert.Ignore("no trophy of this data gives a colour");
        foreach (var (id, grade) in gives) c.Book.Apply(new AchieveMessage.Update(id, new(2, 0, grade, grade, false, 0, new Dictionary<int, long>())));
        int row = -1;
        for (int tab = 1; tab < v.Nodes.Count && row < 0; tab++)
        {
            v.PickTab(tab);
            r.Hand.Run(0.1);
            row = Enumerable.Range(0, v.Count).FirstOrDefault(i => v.RowOf(i).Colors.Count > 0, -1);
        }
        Assert.That(row, Is.GreaterThanOrEqualTo(0), $"one of the {gives.Count} trophies that give a colour is listed");
        var it = v.RowOf(row);
        if (phone)
        {
            var page = (PhoneAchieveWindow)r.Hand.Page;
            var list = page.List.List;
            for (int y = 0; y < list.Content && !r.Hand.Has("trophy " + it.Id); y += list.View.H / 2) { list.Scroll.MoveTo(y); r.Hand.Run(0.5); }
            var card = r.Hand.Part("trophy " + it.Id);
            var fills = card.Icons.Where(i => i.Name == PhoneIcon.Fill).ToList();
            var text = card.Texts.First(t => t.Text == PhoneMarkup.Text(it.Reward));
            Assert.That(fills.Select(f => f.Color), Is.EqualTo(it.Colors.Select(c => (c.Second ?? c.Color) & 0xffffff)));
            Assert.That(text.X, Is.GreaterThan(fills.Max(f => f.Box.Right)));
            return;
        }
        var w = (AchieveWindow)r.Hand.Pc;
        w.List.Bar.MoveTo((int)w.List.Top(row));
        w.MarkAll();
        double told = w.List.X + AchieveWindow.RewardTextX(it), last = 0;
        for (int i = 0; i < it.Colors.Count; i++)
        {
            var p = w.PlaceOf(new((int)AchieveSpot.Color, row * AchieveWindow.InRow + i)).Value;
            Assert.That(p.X, Is.GreaterThanOrEqualTo(i == 0 ? w.List.X + AchieveWindow.RewardX : last));
            last = p.Right;
        }
        Assert.That(told, Is.GreaterThan(last));
        if (w.PlaceOf(new((int)AchieveSpot.Reward, row * AchieveWindow.InRow)) is { } reward) Assert.That(reward.X, Is.EqualTo(told));
    }

    [TestCase(0), TestCase(1), TestCase(3), TestCase(8), TestCase(11)]
    public void ABoxHasAsManySlotsAsItemsInTheMiddle(int items)
    {
        var w = new LevelUpPackageWindow(new LevelUpPackageView());
        Assert.That(w.Shown, Is.EqualTo(LevelUpPackageWindow.Slots), "before a box is named");
        w.View.SetBox(items == 0 ? "" : "a box", [.. Enumerable.Range(0, items).Select(i => new Ms2.Ui.Items.ItemInfoSlot("slot" + i, null, 0, 0x415, 0x800))]);
        int shown = Math.Min(items, LevelUpPackageWindow.Slots);
        Assert.That(w.Shown, Is.EqualTo(shown));
        var at = new List<Place>();
        for (int i = 0; i < w.Places.Count; i++) if (w.Places[i].Part == (int)PackageSpot.Item) at.Add(w.Places[i]);
        Assert.That(at.Count, Is.EqualTo(shown), "each has a tooltip");
        if (shown > 0) Assert.That((at[0].X + at[^1].Right) / 2, Is.EqualTo(w.SlotX(0) + (shown - 1) * LevelUpPackageWindow.ItemStep / 2 + LevelUpPackageWindow.ItemSize / 2).And.EqualTo(LevelUpPackageWindow.W / 2).Within(1));
    }
}
