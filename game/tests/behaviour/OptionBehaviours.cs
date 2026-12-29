using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Skills;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests.Behaviour;

/// <summary>The settings of a tab of the chat: a new one that the chat window has just made.</summary>
public sealed class ChatTabBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "talkPanelSettingMovie";
    protected override string ControllerField => "talkPanelSetting";
    protected override Type Spots => typeof(ChatTabSpot);
    MessengerController Side => Field<List<(MovieDialog Movie, MessengerController Side)>>("messengers")[0].Side;
    List<string> tabs;
    // the native window takes a press on the words, the movie's own ends with them
    protected override Vector2 PointIn(string part, Rect2 box) => part is "switch" or "entire" or "show damage" or "hide damage" ? At(box.Position.X + 12, box.GetCenter().Y) : base.PointIn(part, box);
    (int Alpha, int Font, int Damage, bool Entire) look;
    TalkPanelSettingController C => (TalkPanelSettingController)Controller;

    protected override void Fill()
    {
        tabs = Side.Tabs.Select(t => t.Name).ToList();
        var s = Side.Browser.GlobalScreen;
        look = (s.BackgroundAlpha, s.FontSize, s.ShowDamage, Side.Browser.Global);
    }
    public override void Fresh()
    {
        foreach (string name in Side.Tabs.Select(t => t.Name).Where(n => !tabs.Contains(n)).ToList()) Side.RemoveTabByName(name);
        var s = Side.Browser.GlobalScreen;
        (s.BackgroundAlpha, s.FontSize, s.ShowDamage, Side.Browser.Global) = look;
    }
    protected override void Show()
    {
        Fresh();        // what an applied one left
        Side.AddAdditiveTab();
    }
    public override void CloseAtOnce()
    {
        if (Dialog == null) return;
        C.EscapeClose();
        if (Dialog != null) C.CloseAtOnce();
    }
    public override IEnumerable<(string, string)> State()
    {
        yield return ("tabs", string.Join(", ", Side.Tabs.Select(t => t.Name)));
        var s = Side.Browser.GlobalScreen;
        yield return ("look", $"{s.BackgroundAlpha} {s.FontSize} {s.ShowDamage} {Side.Browser.Global}");
    }

    public override string[] Script => new[]
    {
        "over name; over alpha; over show damage; over hide damage; over entire; over switch 0; over apply; over accept; over close; over title; out",
        "click alpha; out; press alpha; over font; release; click font; pull alpha by -60,0; pull alpha by 200,0; pull font by 40,0; pull font by -200,0; wheel alpha 1; out",
        "click hide damage; click hide damage; click show damage; click entire; out; click entire; double entire; out",
        "click switch 0; click switch 1; click switch 2; click switch 3; click switch 4; click switch 5; out; click switch 0; wheel switch 2 9; click switch 9; click switch 10; click switch 11; click switch 12; click switch 13; click switch 14; out",
        "wheel switch 1 1; wheel switch 1 3; wheel switch 1 -2; wheel switch 1 40; click down arrow; click up arrow; click track; pull thumb by 0,90; pull thumb by 0,-300; out",
        "click name; type ab; key Backspace; out; click apply; out; click apply; click switch 1; click apply; reopen",
        "click name; type ab; key Enter; out; key Escape; reopen",
        "click hide damage; click accept; reopen; click accept; reopen; click close; reopen; click apply; key Escape",
        "press apply; out; release; press accept; out; release; press switch 0; over switch 1; release; right switch 0; pull title by 60,40; pull title by -900,0; out",
    };
    protected override string[] Habits => new[] { "click name", "type a", "key Backspace", "click apply", "click hide damage", "wheel switch 2 2", "click track", "pull alpha by 30,0" };
}

/// <summary>What is picked up by itself.</summary>
public sealed class LootBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "itemGetOptionMovie";
    protected override string ControllerField => "itemGetOption";
    protected override Type Spots => typeof(LootOptionSpot);
    protected override double TitleHeight => 40;
    protected override void Show() => Call("OpenItemGetOption", 1);
    ItemGetOptionDialogController C => (ItemGetOptionDialogController)Controller;
    public override void Fresh()
    {
        var (now, first) = (GameOptions.AutoLoot, new GameOption.AutoLoot());
        (now.Equip, now.Consume, now.Etc, now.Meso, now.Merat, now.Token, now.Other, now.GemStone, now.Pet, now.EquipGrade)
            = (first.Equip, first.Consume, first.Etc, first.Meso, first.Merat, first.Token, first.Other, first.GemStone, first.Pet, first.EquipGrade);
    }
    static string Say(GameOption.AutoLoot o) => $"{o.Equip} {o.Consume} {o.Etc} {o.Meso} {o.Merat} {o.Token} {o.Other} {o.GemStone} {o.Pet} {o.EquipGrade}";
    public override IEnumerable<(string, string)> State()
    {
        yield return ("options", Say(C.Options));
        yield return ("saved", Say(GameOptions.AutoLoot));
    }

    public override string[] Script => new[]
    {
        "over kind 0; over kind 1; over kind 2; over grade; over accept; over cancel; over title; out",
        "click kind 0; click kind 1; click kind 2; click kind 3; click kind 4; click kind 5; click kind 6; click kind 7; click kind 8; out; click kind 1; double kind 2; right kind 2; out",
        "click grade; over grade row 0; over grade row 3; click grade row 3; out; click grade; click grade; click grade; click kind 1; out; click grade; click title; out",
        "click grade; click grade row 5; click grade; click grade row 0; out; click accept; reopen; click cancel; reopen",
        "click kind 1; click accept; reopen; click kind 2; click cancel; reopen; click grade; click grade row 2; click accept; reopen",
        "press kind 1; out; release; press kind 1; over kind 2; release; press accept; out; release; press grade; out; release; out",
        "click grade; key Escape; key Escape; reopen; click grade; wheel grade row 1 1; reopen",
        "pull title by 60,40; pull title by -900,0; click kind 1; key Enter; key Escape",
    };
    protected override string[] Habits => new[] { "click grade", "click grade row 1", "click grade row 4", "click kind 1", "click accept", "click cancel" };
}

/// <summary>The ready ways to spend the skill points.</summary>
public sealed class PresetBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "skillAutoDistributeMovie";
    protected override string ControllerField => "skillAutoDistribute";
    protected override Type Spots => typeof(SkillPresetSpot);
    IReadOnlyList<AutoDistributePreset> presets;
    SkillBookTreeController Book => Field<SkillBookTreeController>("skillBook");
    protected override void Fill() => presets = WindowStates.Presets(Field<UiAssets>("assets"));
    protected override void Show()
    {
        if (Book is not { IsClosed: false }) Call("OpenSkillBook");
        Book.OpenAutoDistribute(presets);
    }
    public override void CloseAtOnce()
    {
        base.CloseAtOnce();
        if (Book is { IsClosed: false }) Book.CloseAtOnce();
    }

    public override string[] Script => new[]
    {
        "over preset 0; over preset 1; over preset 2; over close; over title; out",
        "click preset 0; out; click preset 1; double preset 2; right preset 0; out",
        "press preset 0; over preset 1; release; press preset 0; out; release; press close; out; release; out",
        "pull title by 60,40; pull title by -900,0; click preset 1; reopen; click close; reopen; key Escape",
    };
}

/// <summary>What the pet uses by itself: one item that the bag has, and one that is gone.</summary>
public sealed class PetUseBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "itemAutoUseMovie";
    protected override string ControllerField => "itemAutoUse";
    protected override Type Spots => typeof(PetUseSpot);
    protected override double TitleHeight => 39;
    protected override void Fill() => Fresh();
    public override void Fresh() => Set("offlinePetOptions", WindowStates.PetOptions());
    protected override void Show() => Call("OpenItemAutoUse");
    ItemAutoUseOptionController C => (ItemAutoUseOptionController)Controller;
    public override IEnumerable<(string, string)> State() { yield return ("items", $"{C.ItemIdOf(0)} {C.ItemIdOf(1)}"); }

    public override string[] Script => new[]
    {
        "over slot 0; over slot 1; over when 0; over when 1; over accept; over cancel; over title; out",
        "click when 0; over when row 1; over when row 5; click when row 5; out; click when 0; click when 0; click when 0; click title; out; click when 1; out",
        "click when 0; click when row 9; click accept; reopen; click when 0; click when row 0; click cancel; reopen; click accept; reopen",
        "click slot 0; double slot 0; reopen; right slot 0; out; right slot 1; out; click accept; reopen",
        "drag slot 0 -> slot 1; out; drag slot 0 -> outside; out; drag slot 1 -> outside; out; reopen; drag slot 1 -> slot 0; drag slot 0 -> title; out",
        "click when 0; key Escape; key Escape; reopen; click when 0; wheel when row 3 1; press accept; out; release; press when 0; out; release; out",
        "pull title by 60,40; pull title by -900,0; click when 0; click when row 2; key Enter; key Escape",
    };
    protected override string[] Habits => new[] { "click when 0", "click when row 3", "click when row 8", "drag slot 0 -> slot 1", "right slot 0" };
}

/// <summary>The named sets of skills: a new character with three sets.</summary>
public sealed class SkillSetBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "skillCompactMovie";
    protected override string ControllerField => "skillCompact";
    protected override Type Spots => typeof(SkillSetSpot);
    SkillCompactControlController C => (SkillCompactControlController)Controller;
    // the movie ticks a skill in its small box only
    protected override Vector2 PointIn(string part, Rect2 box) => part == "skill" ? box.Position + At(54, 14) : base.PointIn(part, box);
    protected override void Show()
    {
        Call("OpenSkillCompact");
        _ = Answer(C);
    }
    async Task Answer(SkillCompactControlController to)
    {
        await Driver.Frames(8);
        if (to == C && Dialog != null) to.OnSkillMacro(new SkillMacroPacket { Mode = 0, Tabs = [new("Boss", 0, []), new("Farm", 0, []), new("Third", 0, [])] });
    }
    public override IEnumerable<(string, string)> State()
    {
        yield return ("set", C.CurrentTab);
        yield return ("sets", string.Join("; ", C.Tabs.Select(t => $"{t.Name} {t.KeyAction} {string.Join(",", t.Skills.OrderBy(s => s))}")));
    }

    public override string[] Script => new[]
    {
        "over tab 0; over tab 1; over key; over all; over reset; over skill 0; over skill 1; over close; over title; out",
        "click tab 1; out; click tab 1; click skill 0; out; click skill 1; click skill 0; click tab 0; out; click tab 1; double skill 2; right skill 1; out",
        "click all; out; click reset; out; click skill 0; click reset; click tab 2; click all; click tab 0; out; reopen",
        "right tab 1; over rename; over remove; out; click title; out",
        "right tab 2; click remove; out; right tab 0; click rename; out",
        "right tab 1; out; key Escape",
        "double tab 1; out; double tab 0; out",
        "click key; key F10; out; click key; key F10; click tab 1; click key; key F10; out; right key; out",
        "click key; out; key Escape",
        "click key; click key; out; click key; click title; out; click key; click tab 1; out; click key; click skill 0; out",
        "press skill 0; out; release; press skill 0; over skill 1; release; press all; out; release; press tab 1; out; release; drag skill 0 -> skill 1; drag tab 0 -> tab 1; out",
        "wheel skill 0 1; wheel skill 0 3; wheel skill 0 -5; click down arrow; click up arrow; click track; pull thumb by 0,60; pull thumb by 0,-200; out",
        "over add; click add; right tab 1; click remove; click add; out",
        "pull title by 60,40; pull title by -900,0; click skill 0; click close; reopen; key Escape",
    };
    protected override string[] Habits => new[] { "click tab 0", "click tab 1", "click all", "click reset", "click key", "key F10", "key Escape", "right tab 1", "click remove", "wheel skill 0 1" };
}

/// <summary>The look at an emote.</summary>
public sealed class PreviewBehaviour : PlacedHudBehaviour
{
    protected override string MovieField => "skillPreviewMovie";
    protected override string ControllerField => "skillPreview";
    protected override Type Spots => typeof(SkillPreviewSpot);
    protected override void Show() => Call("PreviewSkillAction", 90200011u);
    // the figure plays the emote
    protected override bool Runs(int part) => part == (int)SkillPreviewSpot.Figure;

    public override string[] Script => new[]
    {
        "over figure; over close; over title; out; click figure; right figure; double figure; wheel figure 2; wheel figure -3; out",
        "press close; out; release; drag figure -> title; pull title by 60,40; pull title by -900,0; out; click close; reopen; key Escape",
    };
}
