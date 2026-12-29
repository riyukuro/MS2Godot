using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using Ms2.Ui.Touch;
using Ms2.Formats.Options;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>What is picked up by itself, the ready ways to spend skill points and what the pet uses by itself, as the engine draws them and as
/// a phone's page, over their real controllers.</summary>
[DataFixture, NonParallelizable]
public class SelfActingWindowTests
{
    static readonly PhoneScreen[] Screens = [new(3120, 1440, 512, 145), new(2400, 1080, 393, 100), new(1280, 720, 267, 60)];

    // ---- what is picked up

    sealed class Loot
    {
        public ProgressHand Hand;
        public readonly ItemGetOptionDialogController C;
        public LootOptionView View;
        public readonly GameOption.AutoLoot Saved = new();
        public int Saves;
        public Loot(bool phone, PhoneScreen? screen = null, double text = 1)
        {
            C = new() { Mode = 1, Saved = () => Saved, SaveCharacterSettings = () => Saves++ };
            void Take(LootOptionView v) => C.Native = View = v;
            Hand = new(C, ProgressData.Of.Model(50), phone, () => { var v = new LootOptionView(); Take(v); var h = new LootOptionWindowHost(C, v, () => Take(null)); return (h, h.Window); },
                kit => { var v = new LootOptionView(); Take(v); var page = new PhoneLootOptionWindow(kit, v); return (page, new PhoneProgressHost(C, page, () => Take(null))); }, screen, text);
        }
        public void Press(LootKind k) { if (Hand.Page != null) Hand.Tap("kind " + (int)k); else Hand.Click(LootOptionSpot.Kind, (int)k); }
        public void Pick(int grade)
        {
            if (Hand.Page != null) { Hand.Tap("grade " + grade); return; }
            Hand.Click(LootOptionSpot.Grade);
            Hand.Click(LootOptionSpot.GradeRow, grade);
        }
        public void Ok() { if (Hand.Page != null) Hand.Tap("accept"); else Hand.Click(LootOptionSpot.Accept); }
    }

    [Test, GameData]
    public void WhatIsPickedUpIsSavedOnceAndOnlyWithOk([Values] bool phone)
    {
        var r = new Loot(phone);
        Assert.That(r.C.IsClosed, Is.False);
        foreach (var k in r.View.Shown.ToList())
        {
            bool was = r.View.On(k);
            r.Press(k);
            Assert.That(r.View.On(k), Is.Not.EqualTo(was), k.ToString());
        }
        if (r.View.GradeCounts) r.Press(LootKind.Equip);
        Assert.That(r.View.GradeCounts, Is.False);
        if (phone) r.Hand.Tap("grade 3"); else Assert.That(r.Hand.Lit(LootOptionSpot.Grade), Is.False);
        Assert.That(r.View.Grade, Is.Not.EqualTo(3), "the grade does not count while no equipment is picked up");
        r.Hand.Run(0.5);
        r.Press(LootKind.Equip);
        r.Pick(3);
        Assert.That((r.View.Grade, r.Saves), Is.EqualTo((3, 0)), "nothing is saved yet");
        r.Hand.Switch(!phone, r.C.ShowAgain);
        Assert.That(r.View.Grade, Is.EqualTo(3), "the other form shows what was changed");
        r.Ok();
        r.Hand.Run(1);
        Assert.That((r.Saves, r.Saved.EquipGrade, r.C.IsClosed), Is.EqualTo((1, 4, true)));
        r.Hand.Close();
    }

    // ---- the windows over their controllers, the same way for each

    static ProgressHand HandOf<TView>(UiController c, UiModel model, bool phone, Func<TView> make, Action<TView> take, Func<TView, Action, (PlacedWindowHost, PlacedWindow)> pc, Func<PhoneKit, TView, PhoneProgressWindow> page,
        PhoneScreen? screen, double text) where TView : WindowView =>
        new(c, model, phone, () => { var v = make(); take(v); return pc(v, () => take(null)); },
            kit => { var v = make(); take(v); var w = page(kit, v); return (w, new PhoneProgressHost(c, w, () => take(null))); }, screen, text);

    // ---- the ready ways to spend the skill points

    sealed class Presets
    {
        public readonly SkillBookAutoDistributeController C;
        public readonly ProgressHand Hand;
        public readonly List<MessageBoxData> Boxes = new();
        public readonly List<int> Applied = new();
        public Presets(bool phone, int count = 3, PhoneScreen? screen = null, double text = 1)
        {
            // names and texts of any kind: the numbers of common strings
            C = new() { Presets = Enumerable.Range(0, count).Select(i => new AutoDistributePreset((0x576 + i).ToString(), "3081", 10, [], [])).ToArray(), ApplyDistribute = Applied.Add, ShowBox = Boxes.Add, TreeClosed = () => false };
            Hand = HandOf(C, ProgressData.Of.Model(50), phone, () => new SkillPresetView(), v => C.Native = v, (v, gone) => { var h = new SkillPresetWindowHost(C, v, gone); return (h, h.Window); }, (kit, v) => new PhoneSkillPresetWindow(kit, v), screen, text);
        }
        public void Choose(int i) { if (Hand.Page != null) Hand.Tap("preset " + i); else Hand.Click(SkillPresetSpot.Preset, i); }
    }

    [Test, GameData]
    public void AWayToSpendTheSkillPointsAsksFirst([Values] bool phone)
    {
        var r = new Presets(phone);
        r.Choose(1);
        Assert.That((r.Boxes.Count, r.Applied.Count, r.C.Selected), Is.EqualTo((1, 0, 1)), "one question, and nothing is spent yet");
        r.Hand.Close();
    }

    /// <summary>A window that keeps the keys to itself still does so in the other form, and gives them back once.</summary>
    [Test, GameData]
    public void AModalWindowKeepsTheKeysThroughASwitch([Values] bool phone, [Values] bool preset)
    {
        KeyInput.BeginScope();
        try
        {
            ProgressHand hand;
            ModalDialogController c;
            Action again = null;
            if (preset) { var r = new Presets(phone); (hand, c) = (r.Hand, r.C); }
            else { var r = new Loot(phone); (hand, c, again) = (r.Hand, r.C, r.C.ShowAgain); }
            (bool, bool, int) Keys() => (KeyInput.Shared.MoveHeld, KeyInput.Shared.AttackHeld, ModalDialogController.ModalDialogId);
            c.SetEntityVisible(true);
            Assert.That(Keys(), Is.EqualTo((true, true, c.TypeId)));
            hand.Switch(!phone, again);
            c.SetEntityVisible(true);
            Assert.That(Keys(), Is.EqualTo((true, true, c.TypeId)));
            c.Close();
            hand.Run(1);
            Assert.That(Keys(), Is.EqualTo((false, false, 0)));
        }
        finally { KeyInput.EndScope(); }
    }

    // ---- what the pet uses

    sealed class Pet
    {
        public readonly ItemAutoUseOptionController C;
        public readonly ProgressHand Hand;
        public PetUseView View;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<MessageBoxData> Boxes = new();
        public readonly int[] Ids;
        public Pet(bool phone, PhoneScreen? screen = null, double text = 1, int carried = 3, int gone = -1)
        {
            var model = ProgressData.Of.Model(50);
            Ids = ItemFunctionSweepTests.ItemIds(ProgressData.Of.Packs).Where(id => model.Tables.Items.Get(id) is { IsConsumable: true }).Take(3).ToArray();
            Item Of(int id) => Array.IndexOf(Ids, id) is >= 0 and var at && at < carried && at != gone ? Item.Create(model.Tables.Items, id, 1) : null;
            C = new() { Saved = () => [new(1, 0.7f, Ids[0]), new(1, 0, 0)], Send = Sent.Add, ShowData = Boxes.Add, FindPetItem = Of, CountPetItems = id => Of(id) != null ? 5 : 0, Carried = () => Ids.Select(Of).Where(i => i != null) };
            Hand = HandOf(C, model, phone, () => new PetUseView(), v => C.Native = View = v, (v, gone) => { var h = new PetUseWindowHost(C, v, gone); return (h, h.Window); }, (kit, v) => new PhonePetUseWindow(kit, v), screen, text);
        }
        public void Less(int row) { if (Hand.Page != null) { Hand.Tap("less " + row); return; } int now = View.Picked(row); Hand.Click(PetUseSpot.When, row); Hand.Click(PetUseSpot.WhenRow, now + 1); }
        public void Ok() { if (Hand.Page != null) Hand.Tap("accept"); else Hand.Click(PetUseSpot.Accept); }
    }

    [Test, GameData]
    public void WhatThePetUsesGoesOutOnceAndOnlyWithOk([Values] bool phone)
    {
        var r = new Pet(phone);
        int was = r.View.Picked(0);
        r.Less(0);
        Assert.That((r.View.Picked(0), r.Sent.Count), Is.EqualTo((was + 1, 0)));
        r.Hand.Switch(!phone, r.C.ShowAgain);
        Assert.That((r.View.Picked(0), r.C.ItemIdOf(0)), Is.EqualTo((was + 1, r.Ids[0])), "the other form shows what was changed");
        r.Ok();
        r.Hand.Run(1);
        Assert.That((r.Sent.Count, r.C.IsClosed), Is.EqualTo((1, true)));
        r.Hand.Close();
    }

    [Test, GameData]
    public void AFingerPutsAnItemInAndTakesItOut()
    {
        var r = new Pet(true);
        r.Hand.Tap("row 1");
        r.Hand.Tap("put " + r.Ids[1]);
        Assert.That(r.C.ItemIdOf(1), Is.EqualTo(r.Ids[1]));
        r.Hand.Tap("take 1");
        Assert.That((r.C.ItemIdOf(1), r.Sent.Count), Is.EqualTo((0, 0)));
        r.Hand.Close();
    }

    /// <summary>An item whose picture cannot be shown is still there, and a right click or the button takes it out.</summary>
    [Test, GameData]
    public void AnItemWithoutAPictureCanBeTakenOut([Values] bool phone)
    {
        var r = new Pet(phone, gone: 0);
        Assert.That((r.C.ItemIdOf(0), r.View.Holds(0), r.View.Holds(1)), Is.EqualTo((r.Ids[0], true, false)));
        r.View.Show(0, null, true);
        if (phone) r.Hand.Tap("take 0");
        else
        {
            var p = r.Hand.Pc.PlaceOf(new((int)PetUseSpot.Slot, 0)).Value;
            Assert.That(r.Hand.Pc.HasRightClick(p.Hit), Is.True);
            r.Hand.Pc.RightDown(p.X + 5, p.Y + 5);
            r.Hand.Pc.RightUp(p.X + 5, p.Y + 5);
        }
        Assert.That((r.C.ItemIdOf(0), r.View.Holds(0)), Is.EqualTo((0, false)));
        r.Hand.Close();
    }

    /// <summary>The card a tap fills without a choice is the one the original fills: an empty one, then one whose item is gone. An item that
    /// is refused, as one the other card has, leaves the choice.</summary>
    [Test, GameData]
    public void WithoutAChoiceTheFreeCardTakesTheItem()
    {
        var r = new Pet(true, gone: 0);
        int Row() => ((PhonePetUseWindow)r.Hand.Page).Row;
        Assert.That(Row(), Is.EqualTo(1), "the empty card before the one whose item is gone");
        r.Hand.Tap("put " + r.Ids[1]);
        Assert.That((r.C.ItemIdOf(1), Row()), Is.EqualTo((r.Ids[1], 0)));
        r.Hand.Run(0.5);
        r.Hand.Tap("put " + r.Ids[1]);
        Assert.That((r.Boxes.Count, r.C.ItemIdOf(0), Row()), Is.EqualTo((1, r.Ids[0], 0)), "the other card has it");
        r.Hand.Run(0.5);
        r.Hand.Tap("put " + r.Ids[2]);
        Assert.That((r.C.ItemIdOf(0), r.C.ItemIdOf(1)), Is.EqualTo((r.Ids[2], r.Ids[1])));
        r.Hand.Close();
    }

    // ---- the named sets of skills

    sealed class Sets
    {
        public readonly SkillCompactControlController C;
        public readonly ProgressHand Hand;
        public SkillSetView View;
        public UiModel Model;
        public int Requests;
        public readonly List<IReadOnlyList<SkillMacroTab>> Saved = new();
        public readonly List<bool> Capture = new();
        public readonly List<MessageBoxData> Boxes = new();
        public bool Keys = true;
        public Sets(bool phone, PhoneScreen? screen = null, double text = 1, params string[] names)
        {
            var packs = ProgressData.Of.Packs;
            Model = ProgressData.Of.Model(50);
            Model.Keys = new KeyTable(packs, "en");
            var t = Model.Tables.Skills;
            var jobs = new JobSystem(t);
            jobs.Read(1, 50, t.Jobs.GetJobData(50).Skills.Select(r => new BookSkill((int)r.SkillId, 1, false, r.IsLearn, false)));
            C = new() { Jobs = jobs, ShowBox = Boxes.Add, SkillTooltip = (id, lv) => new AsTooltip { ["skillDescription"] = "does something", ["statDescription"] = new Dictionary<string, object> { ["level"] = "Lv. " + lv } } };
            C.RequestTabs += () => Requests++;
            C.Save += Saved.Add;
            C.HotKeyCapture += Capture.Add;
            Hand = HandOf(C, Model, phone, () => new SkillSetView(), v => C.Native = View = v, (v, gone) => { var h = new SkillSetWindowHost(C, v, gone); return (h, h.Window); }, (kit, v) => new PhoneSkillSetWindow(kit, v) { HasKeys = () => Keys }, screen, text);
            Assert.That(Requests, Is.EqualTo(1));
            C.OnSkillMacro(new SkillMacroPacket { Mode = 0, Tabs = names.Select(n => new SkillMacroTab(n, 0, [])).ToArray() });
        }
        bool Phone => Hand.Page != null;
        public void Set(int i) { if (Phone) Hand.Tap("set " + i); else Hand.Click(SkillSetSpot.Tab, i); }
        /// <summary>On a phone a second tap comes no sooner than a finger taps twice on purpose.</summary>
        public void Skill(int i) { if (Phone) { Hand.Run(0.5); Hand.Tap("skill " + View.Skills[i].Id); } else Hand.Click(SkillSetSpot.Skill, i); }
        public void Key() { if (Phone) Hand.Tap("key"); else Hand.Click(SkillSetSpot.Key); }
        public void All() { if (Phone) Hand.Tap("all"); else Hand.Click(SkillSetSpot.All); }
        public void Reset() { if (Phone) Hand.Tap("reset"); else Hand.Click(SkillSetSpot.Reset); }
        public void Add() { if (Phone) Hand.Tap("add"); else Hand.Click(SkillSetSpot.Add); }
        void Menu(int tab) { var p = Hand.Pc.PlaceOf(new((int)SkillSetSpot.Tab, tab)).Value; var (x, y) = (p.X + p.Width / 2, p.Y + p.Height / 2); Hand.Pc.RightDown(x, y); Hand.Pc.RightUp(x, y); }
        public void Rename(int tab) { if (Phone) { Set(tab); Hand.Tap("rename"); return; } Menu(tab); Hand.Click(SkillSetSpot.Rename); }
        public void Remove(int tab) { if (Phone) { Set(tab); Hand.Tap("remove"); return; } Menu(tab); Hand.Click(SkillSetSpot.Remove); }
        public SortedSet<uint> In(string name) => C.FindTab(name).Skills;
    }

    [Test, GameData]
    public void APhoneShowsTheKeyOfASetOnlyWithKeysJoined()
    {
        var r = new Sets(true, names: ["one", "two"]);
        bool Shown() => ((PhoneSkillSetWindow)r.Hand.Page).Sets.List.Parts.Exists(p => p.Name == "key");
        r.Set(0);
        Assert.That(Shown(), Is.True);
        r.Keys = false;
        r.Set(1);
        Assert.That(Shown(), Is.False);
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheSkillsOfASetAreTakenInAndOut([Values] bool phone)
    {
        var r = new Sets(phone, names: ["Boss", "Farm"]);
        Assert.That((r.View.Current, r.View.Tabs.Count, r.View.Skills.Count > 0), Is.EqualTo(("Boss", 2, true)));
        r.Set(1);
        Assert.That(r.C.CurrentTab, Is.EqualTo("Farm"));
        uint id = r.View.Skills[0].Id;
        r.Skill(0);
        Assert.That((r.In("Farm").Contains(id), r.In("Boss").Count, r.View.Skills[0].On), Is.EqualTo((true, 0, true)));
        r.Skill(0);
        Assert.That(r.In("Farm"), Is.Empty);
        r.All();
        Assert.That(r.In("Farm"), Is.EquivalentTo(r.C.GetJobSkills()));
        int other = r.View.Skills.ToList().FindIndex(s => !s.Learnt);
        Assert.That(other, Is.GreaterThanOrEqualTo(0), "the archer has not learnt all");
        r.Hand.Switch(!phone, r.C.ShowAgain);
        Assert.That((r.Requests, r.View.Current, r.In("Farm").Count > 0, r.View.Skills[0].On), Is.EqualTo((1, "Farm", true, true)), "the other form goes on with what was changed");
        r.Reset();
        Assert.That(r.In("Farm"), Is.Empty);
        r.C.Close();
        r.Hand.Run(1);
        Assert.That(r.Saved.Count, Is.EqualTo(1), "all sets go out once, when it closes");
        Assert.That(r.Saved[0].Select(t => t.Name), Is.EqualTo(new[] { "Boss", "Farm" }));
        r.Hand.Close();
    }

    [Test, GameData]
    public void ASkillThatIsNotLearntCannotBeTakenIn()
    {
        var r = new Sets(false, names: ["Boss"]);
        int other = r.View.Skills.ToList().FindIndex(s => !s.Learnt);
        r.View.Tick(other);
        Assert.That(r.In("Boss"), Is.Empty);
        r.Hand.Close();
    }

    [Test, GameData]
    public void ASetTakesAKeyAndTheMoveGateOpensAgain([Values] bool phone)
    {
        var r = new Sets(phone, names: ["Boss", "Farm"]);
        r.Capture.Clear();
        r.Key();
        Assert.That((r.View.Asking, r.C.CapturingKey, r.Capture.LastOrDefault()), Is.EqualTo((true, true, true)));
        int key = Enumerable.Range(2, 80).First(k => KeyTable.IsKeyRebindable(k) && r.Model.Keys.GetKeyAction(k) == 0);
        Assert.That(r.C.OnKey(key), Is.True);
        Assert.That((r.View.Asking, r.C.CapturingKey, r.Capture.LastOrDefault(true)), Is.EqualTo((false, false, false)), "a taken key ends it, and the player can move again");
        Assert.That((r.View.KeyName, r.C.FindTab("Boss").KeyAction), Is.EqualTo((r.Model.Keys.GetKeyName(key), SkillCompactControlController.FirstTabKeyAction)));
        // a press on anything else leaves the field as it was
        r.Set(1);
        r.Key();
        Assert.That(r.View.Asking, Is.True);
        r.Set(0);
        Assert.That((r.View.Asking, r.C.CapturingKey, r.Capture.LastOrDefault(true)), Is.EqualTo((false, false, false)));
        // and so does the switch to the other form
        r.Key();
        r.Hand.Switch(!phone, r.C.ShowAgain);
        Assert.That((r.View.Asking, r.C.CapturingKey, r.Capture.LastOrDefault(true), r.View.KeyName), Is.EqualTo((false, false, false, r.Model.Keys.GetKeyName(key))));
        r.Hand.Close();
    }

    [Test, GameData]
    public void AfterAResetTheNextKeyIsNotTaken([Values] bool phone)
    {
        var r = new Sets(phone, names: ["Boss"]);
        int key = Enumerable.Range(2, 80).First(k => KeyTable.IsKeyRebindable(k) && r.Model.Keys.GetKeyAction(k) == 0);
        r.Key();
        r.C.OnKey(key);
        r.All();
        r.Reset();
        Assert.That((r.C.FindTab("Boss").KeyAction, r.View.KeyName, r.In("Boss").Count), Is.EqualTo((0L, "", 0)));
        Assert.That((r.View.Asking, r.C.CapturingKey, r.Capture.LastOrDefault(true)), Is.EqualTo((false, false, false)), "a key to walk is no answer to anything");
        Assert.That((r.C.OnKey(key), r.C.OnKey(1), r.Boxes.Count), Is.EqualTo((false, false, 0)));
        r.Hand.Close();
    }

    [Test, GameData]
    public void SetsAreAddedRenamedAndRemoved([Values] bool phone)
    {
        var r = new Sets(phone, names: ["Boss", "Farm"]);
        r.Add();
        Assert.That(r.Boxes.Count, Is.EqualTo(1), "it asks for the name");
        r.Rename(1);
        Assert.That((r.Boxes.Count, r.View.Tabs.Count), Is.EqualTo((2, 2)));
        r.Set(1);
        r.Remove(1);
        Assert.That((r.C.CurrentTab, r.View.Current, string.Join(",", r.View.Tabs), r.C.Tabs.Count), Is.EqualTo(("Boss", "Boss", "Boss", 1)), "the one before it opens");
        r.View.Remove(0);
        Assert.That(r.C.Tabs.Count, Is.EqualTo(1), "the first one stays");
        r.Hand.Close();
    }

    // ---- the look at an emote

    static ProgressHand Preview(bool phone, out SkillPreviewController made, PhoneScreen? screen = null, double text = 1)
    {
        var c = made = new SkillPreviewController { Skill = _ => null, HasLocalPlayer = () => true };
        c.Open();
        return HandOf(c, ProgressData.Of.Model(50), phone, () => new SkillPreviewView(), v => c.Native = v, (v, gone) => { var h = new SkillPreviewWindowHost(c, v, gone); return (h, h.Window); }, (kit, v) => new PhoneSkillPreviewWindow(kit, v), screen, text);
    }

    static (Sets Rig, TouchSets Touch) OnTouch(params string[] names)
    {
        var r = new Sets(true, names: names);
        var touch = new TouchSets();
        r.C.TouchPlaces = touch;
        r.C.ConfigsChanged += touch.Follow;
        r.Hand.Switch(true, r.C.ShowAgain);
        return (r, touch);
    }

    [Test, GameData]
    public void ASetGoesOnARoundButtonAndOff()
    {
        var (r, touch) = OnTouch("Boss", "Farm");
        r.Set(1);
        r.Hand.Tap("touch");
        r.Hand.Tap("touch 9");
        Assert.That((touch.ActionOf(9), touch.On(9)?.Name, r.View.TouchPlace), Is.EqualTo((SkillCompactControlController.FirstTabKeyAction, "Farm", 9)), "a set without a key gets its action");
        r.Set(0);
        Assert.That(r.View.TouchPlace, Is.EqualTo(-1), "each set has its own button");
        r.Hand.Tap("touch");
        r.Hand.Tap("touch 9");
        Assert.That((touch.On(9)?.Name, r.C.FindTab("Farm").KeyAction), Is.EqualTo(("Boss", SkillCompactControlController.FirstTabKeyAction)));
        r.Hand.Tap("touch");
        r.Hand.Tap("touch off");
        Assert.That((touch.ActionOf(9), r.View.TouchPlace), Is.EqualTo((0L, -1)));
        r.C.Close();
        Assert.That(r.Saved.Single().Select(t => t.KeyAction), Is.EqualTo(new[] { SkillCompactControlController.FirstTabKeyAction + 1, SkillCompactControlController.FirstTabKeyAction }), "the save has what it always had");
    }

    /// <summary>Two sets, the first without a key: the second one's key taken away would hand its button's action to no set.</summary>
    [Test, GameData]
    public void ASetOnAButtonKeepsItsActionWhenItsKeyIsAskedForAgain()
    {
        var (r, touch) = OnTouch("Boss", "Farm");
        int[] free = Enumerable.Range(0x02, 0x80).Where(k => KeyTable.IsKeyRebindable(k) && r.Model.Keys.GetKeyAction(k) == 0).Take(3).ToArray();
        r.Key();
        r.C.OnKey(free[0]);
        r.Set(1);
        r.Key();
        r.C.OnKey(free[1]);
        r.Hand.Tap("touch");
        r.Hand.Tap("touch 3");
        const long Second = SkillCompactControlController.FirstTabKeyAction + 1;
        Assert.That(touch.ActionOf(3), Is.EqualTo(Second));
        r.Set(0);
        r.Reset();
        Assert.That(r.C.FindTab("Boss").KeyAction, Is.Zero);
        r.Set(1);
        r.Key();
        Assert.That(touch.On(3)?.Name, Is.EqualTo("Farm"), "the button works while the key is asked for");
        r.C.OnKey(free[2]);
        Assert.That((r.C.FindTab("Farm").KeyAction, r.Model.Keys.GetKeyAction(free[2]), touch.On(3)?.Name), Is.EqualTo((Second, Second, "Farm")));
        r.Reset();
        Assert.That((touch.PlaceOf(Second), r.C.FindTab("Farm").KeyAction), Is.EqualTo((-1, 0L)), "the reset takes the button as it takes the key");
        r.Hand.Close();
    }

    [Test, GameData]
    public void ARemovedSetLeavesItsButton()
    {
        var (r, touch) = OnTouch("Boss", "Farm");
        r.Set(1);
        r.Hand.Tap("touch");
        r.Hand.Tap("touch 0");
        r.Remove(1);
        Assert.That((touch.PlaceOf(SkillCompactControlController.FirstTabKeyAction), r.View.Current, r.View.TouchPlace), Is.EqualTo((-1, "Boss", -1)));
        r.Hand.Close();
    }

    [Test, GameData]
    public void TheFigureTurnsWithTheRightButtonAndComesNearerWithTheWheel()
    {
        var hand = Preview(false, out var c);
        c.Native.ShowFigure(true);
        var p = hand.Pc.PlaceOf(new((int)SkillPreviewSpot.Figure, 0)).Value;
        var (x, y) = (p.X + 100, p.Y + 100);
        var before = c.Avatar.Angle;
        hand.Pc.MouseMove(x, y);
        hand.Pc.RightDown(x, y);
        hand.Pc.MouseMove(x + 60, y);
        uint turning = CursorDelegate.Current;
        Assert.That(turning, Is.Not.EqualTo((uint)CursorDelegate.Hand), "the turning cursor shows");
        hand.Pc.RightUp(x + 60, y);
        Assert.That(c.Avatar.Angle, Is.Not.EqualTo(before));
        Assert.That(CursorDelegate.Current, Is.Not.EqualTo(turning), "the turning cursor goes with the button");
        before = c.Avatar.Angle;
        hand.Pc.MouseMove(x, y);
        hand.Pc.MouseDown(x, y);
        hand.Pc.MouseMove(x + 60, y);
        hand.Pc.MouseUp(x + 60, y, false);
        Assert.That(c.Avatar.Angle, Is.EqualTo(before), "the left button holds the figure and does not turn it");
        hand.Close();
    }

    // ---- what holds for each of them

    /// <summary>Closes the window, opens its movie and tells when that stands elsewhere on a full HD screen: half a pixel is seen.</summary>
    internal static string Astray(string name, ProgressHand hand, UiController c, WindowView view, UiModel model)
    {
        var (w, h) = view.CentredSize;
        hand.Close();
        if (!DataMovie(c.Movie)) return null;
        var movie = HudTests.Load(c, model);
        c.Layout(1920, 1080);
        var e = (AsDisplayObject)movie.Entity;
        var own = (X: (1920 - w) / 2, Y: (1080 - h) / 2);
        return Math.Abs(own.X - e.x) > .01 || Math.Abs(own.Y - e.y) > .01 ? $"{name}: {own} instead of {e.x}, {e.y}; the movie is {movie.Get(e, "width")} x {movie.Get(e, "height")}" : null;
    }

    /// <summary>The window stands in the middle of the screen as the movie does. The presets are in the middle by the buttons there are
    /// (<see cref="NativeWindowPlaceTests.TheSkillPresetsOpenInTheMiddleWithAnyNumberOfThem"/>).</summary>
    [Test, GameData]
    public void EachStandsWhereItsMovieDoes()
    {
        var model = ProgressData.Of.Model(50);
        var wrong = new List<string>();
        void Same(string name, ProgressHand hand, UiController c, WindowView view) { if (Astray(name, hand, c, view, model) is { } one) wrong.Add(one); }
        var loot = new Loot(false);
        Same("loot", loot.Hand, loot.C, loot.View);
        var pet = new Pet(false);
        Same("pet", pet.Hand, pet.C, pet.View);
        var sets = new Sets(false, names: ["Boss"]);
        Same("sets", sets.Hand, sets.C, sets.View);
        var look = Preview(false, out var preview);
        Same("preview", look, preview, preview.Native);
        Assert.That(string.Join("\n", wrong), Is.Empty);
    }
    /// <summary>The rows of a list that is full to its last place stand lower: the knight's in the global version.</summary>
    [Test, GameData]
    public void TheSkillsStandWhereTheMovieHasThem([Values(10, 40)] int job)
    {
        var r = new Sets(false, names: ["Boss"]);
        var t = r.Model.Tables.Skills;
        r.C.Jobs = new JobSystem(t);
        r.C.Jobs.Read(1, job, t.Jobs.GetJobData(job).Skills.Select(k => new BookSkill((int)k.SkillId, 1, false, k.IsLearn, false)));
        void Set() => r.C.OnSkillMacro(new SkillMacroPacket { Mode = 0, Tabs = [new SkillMacroTab("Boss", 0, [])] });
        Set();
        int count = r.View.Skills.Count;
        double own = r.Hand.Pc.PlaceOf(new((int)SkillSetSpot.Skill, count - 1)).Value.Y;
        var centred = ((object)r.View.CentredSize.Width, (object)r.View.CentredSize.Height);
        r.Hand.Close();
        r.C.Native = null;
        var movie = HudTests.Load(r.C, r.Model);
        Set();
        for (int i = 0; i < 20; i++) movie.Player.Advance(1000.0 / 60, 1);
        var cells = (AsContainer)((AsContainer)movie.FindNamed("m_skillList")).Children[1];
        double top = ((AsDisplayObject)movie.Entity).LocalToGlobal(0, 0).Item2;
        Assert.That(centred, Is.EqualTo((movie.Get(movie.Entity, "width"), movie.Get(movie.Entity, "height"))));
        Assert.That((count, own), Is.EqualTo((cells.Children.Count, Math.Round(cells.Children[^1].LocalToGlobal(0, 0).Item2 - top, 3))));
    }

    static bool DataMovie(string name) => TestData.Movies(ProgressData.Of.Packs).Movie(name) != null;

    static IEnumerable<(string Name, Func<bool, PhoneScreen?, double, ProgressHand> Open)> All() =>
    [
        ("loot", (phone, screen, text) => new Loot(phone, screen, text).Hand),
        ("presets", (phone, screen, text) => new Presets(phone, 3, screen, text).Hand),
        ("one preset", (phone, screen, text) => new Presets(phone, 1, screen, text).Hand),
        ("pet", (phone, screen, text) => new Pet(phone, screen, text).Hand),
        ("pet without items", (phone, screen, text) => new Pet(phone, screen, text, 0).Hand),
        ("one set", (phone, screen, text) => new Sets(phone, screen, text, "Boss").Hand),
        ("three sets", (phone, screen, text) => new Sets(phone, screen, text, "Boss", "Farm", "Third").Hand),
        ("preview", (phone, screen, text) => { var h = Preview(phone, out var c, screen, text); c.Native.ShowFigure(true); return h; }),
    ];

    [Test, GameData]
    public void ThePagesFitEveryPhone([Values(0, 1, 2)] int screen, [Values(1, 1.5, 2)] double text)
    {
        foreach (var (name, open) in All())
        {
            var hand = open(true, Screens[screen], text);
            hand.PartsFit(name);
            foreach (var p in hand.Page.Areas.Where(a => a.List != null).SelectMany(a => a.List.Parts))
                foreach (var t in p.Texts) Assert.That(t.X, Is.InRange(p.Box.X, p.Box.X + p.Box.W), $"{name}: {t.Text} on {p.Name}");
            hand.Close();
        }
    }

    [Test, GameData]
    public void AGamepadReachesEveryPlaceAndARestingWindowMakesNothing()
    {
        foreach (var (name, open) in All())
        {
            var hand = open(false, null, 1);
            TestContext.WriteLine(name);
            hand.PadReachesAll();
            hand.RestsForNothing();
            hand.Close();
            hand = open(true, null, 1);
            hand.RestsForNothing();
            hand.Close();
        }
    }
}
