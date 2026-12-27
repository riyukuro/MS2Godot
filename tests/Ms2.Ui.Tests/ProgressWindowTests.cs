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
    public enum Kind { Trophy, Daily, DailyReward, Adventure, AdventureMission, Ability, Mastery }

    static readonly Kind[] Kinds = Enum.GetValues<Kind>();
    /// <summary>One for each window.</summary>
    static readonly Kind[] Windows = [Kind.Trophy, Kind.Daily, Kind.Adventure, Kind.Ability, Kind.Mastery];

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
        var r = Rig.Of(kind, true);
        r.Hand.TapFirst(kind switch { Kind.Trophy => "kinds", Kind.Ability => "ability ", Kind.Mastery => "result ", _ => "item " });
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
}
