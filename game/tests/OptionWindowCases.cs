using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;
using Key = Godot.Key;

namespace Ms2Godot.Tests;

/// <summary>What is picked up by itself: the options of the pet, whose answer is sent.</summary>
sealed class LootCase : TableCase
{
    public override string MovieField => "itemGetOptionMovie";
    public override string ControllerField => "itemGetOption";
    public override Type Page => typeof(PhoneLootOptionWindow);
    public override void Prepare() { }
    public override void Open() => D.Call("OpenItemGetOption", 1);
    public override Task Pictures() => Walk(("kind", 60, 100, true), ("grades", 260, 62, true), ("grade", 260, 124, true));

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (LootOptionWindow)window;
        bool was = w.View.On(LootKind.Consume);
        await D.Click(LootOptionSpot.Kind, (int)LootKind.Consume);
        D.Check(w.View.On(LootKind.Consume) != was, "a press switches one kind");
        await D.Click(LootOptionSpot.Grade);
        await D.Look("grades");
        await D.Press(Key.Escape);
        D.Check(!w.GradesOpen && D.IsOpen, "the first Escape closes only the choices");
        await D.Click(LootOptionSpot.Grade);
        await D.Click(LootOptionSpot.GradeRow, 3);
        D.Check(w.View.Grade == 3, "the grade");
        await D.Look("grade");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneLootOptionWindow)page;
        bool was = w.View.On(LootKind.Etc);
        await D.Tap(w.Kinds, "kind " + (int)LootKind.Etc);
        await D.Tap(w.Grades, "grade 2");
        D.Check(w.View.On(LootKind.Etc) != was && w.View.Grade == 2, "a tap switches a kind and picks a grade");
        await D.Look("changed");
    }
}

/// <summary>The ready ways to spend the skill points, those of the first job that has some.</summary>
sealed class PresetCase : TableCase
{
    public override string MovieField => "skillAutoDistributeMovie";
    public override string ControllerField => "skillAutoDistribute";
    public override bool OwnMiddle => true;
    public override Type Page => typeof(PhoneSkillPresetWindow);
    IReadOnlyList<AutoDistributePreset> presets;
    public override void Prepare() => presets = WindowStates.Presets(D.Field<UiAssets>("assets"));
    public override void Open()
    {
        if (D.Field<SkillBookTreeController>("skillBook") is not { IsClosed: false }) D.Call("OpenSkillBook");
        D.Field<SkillBookTreeController>("skillBook").OpenAutoDistribute(presets);
    }
    public override Task Pictures() => Walk(("tip", 140, 75, false), ("ask", 140, 75, true));

    public override async Task Mouse(PlacedWindow window)
    {
        await D.Over((int)SkillPresetSpot.Preset, 1);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        await D.Click(SkillPresetSpot.Preset, 0);
        await D.Look("ask");
        D.Check(MessageBoxLayer.Instance?.Shown == true, "it asks before the points are spent");
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneSkillPresetWindow)page;
        await D.Tap(w.List, "preset 1");
        await D.Look("ask", measure: false);
        D.Check(MessageBoxLayer.Instance?.Shown == true, "it asks before the points are spent");
        await D.Press(Key.Escape);
        await D.Seconds(0.5);
    }
}

/// <summary>What the pet uses by itself: one item that the bag has, and one that is gone.</summary>
sealed class PetUseCase : TableCase
{
    const int Other = WindowStates.PetOther;
    public override string MovieField => "itemAutoUseMovie";
    public override string ControllerField => "itemAutoUse";
    public override Type Page => typeof(PhonePetUseWindow);
    ItemAutoUseOptionController C => (ItemAutoUseOptionController)D.Controller;
    public override void Prepare() => D.Set("offlinePetOptions", WindowStates.PetOptions());
    public override void Open() => D.Call("OpenItemAutoUse");
    public override void Listen() => C.Send = D.Sent.Add;
    public override Task Pictures() => Walk(("tip", 60, 90, false), ("whens", 200, 107, true), ("when", 200, 150, true), ("off", 200, 187, true));

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (PetUseWindow)window;
        await D.Over((int)PetUseSpot.Slot, 0);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        await D.Click(PetUseSpot.When, 0);
        await D.Look("whens");
        await D.Click(PetUseSpot.WhenRow, 5);
        D.Check(w.View.Picked(0) == 5, "the health it is used below");
        await D.Click(PetUseSpot.When, 1);
        D.Check(w.Open < 0, "an item that is gone has no choice");
        await D.Click(PetUseSpot.Accept);
        await Sent();
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhonePetUseWindow)page;
        await D.Tap(w.Cards, "less 0");
        D.Check(w.View.Picked(0) == 4, "a step down");
        await D.Tap(w.Cards, "row 1");
        await D.Tap(w.Items, "put " + Other);
        D.Check(C.ItemIdOf(1) == Other && w.View.Enabled(1), "a tap puts the item into the chosen card");
        await D.Look("put");
        await D.Tap(w.Cards, "take 1");
        D.Check(C.ItemIdOf(1) == 0, "and out again");
        await D.Tap(w.Cards, "accept");
        await Sent();
    }

    async Task Sent()
    {
        D.Once<PetOptionsRequest>("the options");
        await D.Seconds(0.8);
        D.Check(!D.IsOpen, "it closes when it is sent");
        await D.OpenIt();
        await D.Seconds(0.5);
    }
}

/// <summary>The named sets of skills: a character who has learnt some of them, with two sets.</summary>
sealed class SkillSetCase : TableCase
{
    public override string MovieField => "skillCompactMovie";
    public override string ControllerField => "skillCompact";
    SkillCompactControlController C => (SkillCompactControlController)D.Controller;
    public override void Prepare() { }
    public override void Open()
    {
        D.Call("OpenSkillCompact");
    }
    public override async Task Pictures()
    {
        // the answer to the window's own question comes a frame after it opens
        C.OnSkillMacro(new SkillMacroPacket { Mode = 0, Tabs = [new("Boss", 0, []), new("Farm", 0, []), new("Third", 0, [])] });
        await D.Seconds(0.3);
        await D.Look("first");
        if (!D.WalksAlong) return;
        async Task Step(string name, double x, double y, bool press, int times = 1, Godot.MouseButton b = Godot.MouseButton.Left)
        {
            for (int i = 0; i < times; i++) await D.On(x, y, press && b == Godot.MouseButton.Left);
            if (b == Godot.MouseButton.Right) await D.RightPress();
            await D.Seconds(0.8);
            await D.Look(name, aside: press);
            Godot.GD.Print($"   after {name}: {string.Join(", ", C.Tabs.Select(t => t.Name))}, current {C.CurrentTab}, box {MessageBoxLayer.Instance?.Shown}");
            if (MessageBoxLayer.Instance?.Shown == true) { await D.Press(Key.Escape); await D.Seconds(0.6); }
        }
        await Step("tab-over", 190, 66, false);
        await Step("tab2", 190, 66, true);
        await Step("tab2-again", 190, 66, true);
        await Step("tab2-double", 190, 66, true, 2);
        await Step("tab2-right", 190, 66, true, 1, Godot.MouseButton.Right);
        await Step("tab1-double", 60, 66, true, 2);
        await Step("tab2-corner-over", 240, 60, false);
        await Step("tab2-corner", 240, 60, true);
        await Step("skill-over", 50, 155, false);
        await Step("skill", 50, 155, true);
        await Step("check", 68, 137, true);
        await Step("key-over", 175, 100, false);
        await Step("key", 175, 100, true);
        await Step("key-again", 175, 100, true);
        await Step("add", 288, 66, true);
    }

    public override async Task Mouse(PlacedWindow window)
    {
        var w = (SkillSetWindow)window;
        int own = OwnSkill(w.View);
        uint id = w.View.Skills[own].Id;
        await D.Click(SkillSetSpot.Tab, 1);
        D.Check(C.CurrentTab == "Farm" && w.View.CurrentIndex == 1, "a press opens the second set");
        await D.Click(SkillSetSpot.Skill, own);
        D.Check(C.FindTab("Farm").Skills.Contains(id) && !C.FindTab("Boss").Skills.Contains(id), "a press takes the skill into the open set");
        await D.Look("skill");
        await D.Over((int)SkillSetSpot.Skill, own);
        await D.Seconds(0.8);
        await D.Look("tip", aside: false);
        await D.Click(SkillSetSpot.Key);
        D.Check(w.View.Asking, "the field asks for a key");
        await D.Look("key");
        await D.Press(TakenKey);
        await D.Seconds(0.6);
        D.Check(MessageBoxLayer.Instance?.Shown == true && C.FindTab("Farm").KeyAction == 0, "a key that does something already is asked about first");
        await D.Look("key-taken");
        await D.Press(Key.Enter);
        await D.Seconds(0.6);
        D.Check(!w.View.Asking && w.View.KeyName.Length > 0 && C.FindTab("Farm").KeyAction != 0, "the key is taken after a yes");
        await D.Look("key-set");
        await D.Click(SkillSetSpot.All);
        D.Check(C.FindTab("Farm").Skills.Count > 1, "all of them");
        await D.Over((int)SkillSetSpot.Tab, 2);
        await D.RightPress();
        await D.Look("menu", aside: false);
        await D.Press(Key.Escape);
        D.Check(D.IsOpen && w.Menu < 0, "the first Escape closes only the small box");
        await D.Over((int)SkillSetSpot.Tab, 2);
        await D.RightPress();
        await D.Click(SkillSetSpot.Remove);
        D.Check(w.View.Tabs.Count == 2 && C.CurrentTab == "Farm", "a set is removed and the open one stays");
        await D.Click(SkillSetSpot.Add);
        await D.Seconds(0.6);
        D.Check(MessageBoxLayer.Instance?.Shown == true, "a new set asks for its name");
        await D.Look("add");
        await D.Press(Key.Escape);
        await D.Seconds(0.6);
        D.Check(D.IsOpen && w.View.Tabs.Count == 2, "without a name there is no new set");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneSkillSetWindow)page;
        int own = OwnSkill(w.View);
        uint id = w.View.Skills[own].Id;
        await D.Tap(w.Sets, "set 1");
        D.Check(C.CurrentTab == "Farm", "a tap opens the second set");
        await D.Tap(w.List, "skill " + id);
        D.Check(C.FindTab("Farm").Skills.Contains(id), "a tap takes the skill in");
        await D.Look("skill");
        await D.Tap(w.List, "all");
        D.Check(C.FindTab("Farm").Skills.Count > 1, "all of them");
        await D.Tap(w.Sets, "set 2");
        await D.Tap(w.Sets, "remove");
        D.Check(w.View.Tabs.Count == 2 && C.CurrentTab == "Farm", "the open set is removed and the one before it opens");
        await D.Look("removed");
        // the round buttons are off in this check: a place of its own stands for theirs, and one is picked for the open set
        C.TouchPlaces = new();
        C.PutOnTouch(0);
        await D.Tap(w.Sets, "touch");
        D.Check(w.PopupName != null, "the round buttons are shown to pick one");
        await D.Look("buttons");
        await D.Tap(w.Popup, "touch 2");
        D.Check(w.PopupName == null && w.View.TouchPlace == 2 && C.TouchPlaces.PlaceOf(C.FindTab("Farm").KeyAction) == 2, "a tap puts the open set on a round button");
        await D.Look("button");
    }

    /// <summary>Sitting down in the Korean version, whose key is free in the global one: the world map there.</summary>
    Key TakenKey => Model.Tables.Locale == "NA" ? Key.M : Key.F12;
    static int OwnSkill(SkillSetView v) { for (int i = 0; i < v.Skills.Count; i++) if (v.Skills[i].Learnt) return i; return 0; }
}

/// <summary>The look at an emote.</summary>
sealed class PreviewCase : TableCase
{
    public override string MovieField => "skillPreviewMovie";
    public override string ControllerField => "skillPreview";
    public override void Prepare() { }
    public override void Open() => D.Call("PreviewSkillAction", 90200011u);
    public override async Task Pictures()
    {
        await D.Seconds(2);
        await D.Look("first");
        if (!D.WalksAlong) return;
        await D.On(230, 300);
        await D.Seconds(0.8);
        await D.Look("over", aside: false);
    }

    SkillPreviewController C => (SkillPreviewController)D.Controller;

    public override async Task Mouse(PlacedWindow window)
    {
        var before = C.Avatar.Angle;
        await D.Over((int)SkillPreviewSpot.Figure);
        await D.RightDrag(120, 0);
        D.Check(C.Avatar.Angle != before, "the figure turns with the right button");
        await D.Look("turned");
    }

    public override async Task Fingers(PhoneWindow page)
    {
        var w = (PhoneSkillPreviewWindow)page;
        var before = C.Avatar.Angle;
        await D.Swipe(w.Middle, "turn", 200);
        D.Check(C.Avatar.Angle != before, "a finger over the figure turns it");
        await D.Tap(w.Middle, "nearer", 2);
        await D.Look("nearer");
    }
}
