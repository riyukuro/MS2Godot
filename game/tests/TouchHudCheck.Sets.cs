using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Touch;
using Ms2Godot.Movement;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// A round button with a skill set (<c>--part sets</c>): it holds the set's action while the finger is on it, and nothing leaves the
/// action held: the finger lifts or slides off, the pages turn, the application goes away, a window, a box, a cut scene or a text field
/// comes, the character dies, rides or changes the field, the options change, the set goes. What takes the button from a finger that
/// stays down does not press it again by itself; the next touch does.
/// </summary>
public partial class TouchHudDriver
{
    TouchSets SetPlaces => (TouchSets)Get("touchSets");
    const long SetAction = SkillCompactControlController.FirstTabKeyAction;
    const int HoldWait = 300;       // past the time in which a finger can still be a tap or a page's flick
    bool SetHeld(long action = SetAction) => (bool)Call("CompactActionDown", action);

    IEnumerator<int> Sets()
    {
        Settings.TouchHelpRead = true;
        Settings.TouchMode = TouchOptions.Mode.On;
        yield return Settle(2500);
        Check((bool)Get("touchUp"), "the controls do not come up");
        var me = (Player)Get("touchPlayer");
        me.SetBattleStance(true, 9999f);
        // the skills that stand on the first buttons, as two sets
        var skills = Enumerable.Range(0, TouchLayout.Slots).Select(i => PlayerInfo.ShownEntry(i).SkillId).Where(id => id != 0).Distinct().Take(4).Select(id => (int)id).ToList();
        Check(skills.Count >= 2, $"{skills.Count} skills on the buttons");
        Call("FeedCompactConfigs", new List<SkillMacroTab> { new("First", SetAction, skills.Take(2).ToList()), new("Second", SetAction + 1, skills.Skip(1).ToList()) }, true);
        const int place = 1;
        int slot = layout.SlotOf(place, 0), other = layout.SlotOf(place, 1);
        SetPlaces.Put(SetAction, slot);
        yield return Settle(600);
        var shown = ((TouchSlot[])Get("touchSlots"))[slot];
        Check(shown.Set == SetAction && shown.SetSkill != 0 && Settings.TouchSetPlace(0) == slot + 1, $"the button shows set {shown.Set:x} with skill {shown.SetSkill}, kept at {Settings.TouchSetPlace(0)}");
        Shot("sets");
        yield return 1;

        var at = new Vector2(layout.X((TouchButton)place), layout.Y((TouchButton)place));
        float r = layout.Radius((TouchButton)place);
        var outward = (at - new Vector2(layout.Width, layout.Height) * .5f).Normalized() * -3f * r;

        // a finger down, still, and up
        Check(!SetHeld(), "held before a finger");
        Finger(0, at, true);
        yield return Settle(HoldWait);
        Check(SetHeld() && !SetHeld(SetAction + 1), "a finger does not hold its set, or holds the other");
        Shot("sets-held");
        yield return (int)(TouchReader.LongMs / 10);
        Check(SetHeld(), "the set is let go while the finger stays");
        Finger(0, at, false);
        yield return 3;
        Check(!SetHeld(), "the set stays held after the finger");

        // off the button and back on it
        Finger(0, at, true);
        yield return Settle(HoldWait);
        Drag(0, at + outward);
        yield return 3;
        Check(!SetHeld(), "the finger slid off, and the set is held");
        Drag(0, at);
        yield return 3;
        Check(SetHeld(), "the finger is back, and the set is not held");
        Drag(0, at + outward);
        yield return 3;
        Finger(0, at + outward, false);
        yield return 3;
        Check(!SetHeld(), "the finger lifted beside the button, and the set is held");

        // a second finger turns the page: the first keeps its set until it lifts, and the slot under it is not used
        var view = (TouchView)Get("touchView");
        var from = layout.PagePlaces > 3 ? 3 : 2;
        Finger(0, at, true);
        yield return Settle(HoldWait);
        int page = Reader.Page;
        TurnPageBy(1, from);
        yield return 3;
        Say($"page {page + 1} to {Reader.Page + 1} while the set is held: held {SetHeld()}");
        if (Reader.Page != page) Check(SetHeld(), "the page turned under a finger that stays, and its set is let go");
        Forget();
        Finger(0, at, false);
        yield return 3;
        Check(!SetHeld() && UsedSlot < 0, $"after the page turned the finger lifts: held {SetHeld()}, slot {UsedSlot + 1} used");
        for (int i = 0; i < 3 && Reader.Page != 0; i++) { TurnPageBy(1, from); yield return 6; }
        Check(Reader.Page == 0, "the first page does not come back");

        // what takes the finger's button away
        var layers = MovieLayerHost.Layers;
        LineEdit field = null;
        MessageBoxData box = null;
        var photo = Ms2.Ui.InputBlock.PhotoMode;
        var ways = new (string What, Action Away, Action Back)[]
        {
            ("the application goes away", () => { GetTree().Root.PropagateNotification((int)NotificationApplicationPaused); GetTree().Root.PropagateNotification((int)NotificationApplicationFocusOut); },
                () => { GetTree().Root.PropagateNotification((int)NotificationApplicationResumed); GetTree().Root.PropagateNotification((int)NotificationApplicationFocusIn); }),
            ("the window loses the focus", () => GetTree().Root.PropagateNotification((int)NotificationApplicationFocusOut), () => GetTree().Root.PropagateNotification((int)NotificationApplicationFocusIn)),
            ("a window opens", () => Call("ToggleInventory"), () => Call("ToggleInventory")),
            ("a box asks", () => MessageBoxQueue.Show(box = MessageBoxQueue.Create(0, "A box", null, "")), () => MessageBoxQueue.Withdraw(box)),
            ("a cut scene", layers.EnterCutScene, layers.LeaveCutScene),
            ("the HUD is hidden", () => layers.SetHudHidden(true), () => layers.SetHudHidden(false)),
            ("a text field", () => { hud.AddChild(field = new LineEdit()); field.GrabFocus(); }, () => field.Free()),
            ("a photo", () => Ms2.Ui.InputBlock.PhotoMode = static () => true, () => Ms2.Ui.InputBlock.PhotoMode = photo),
            ("the character dies", () => me.DeadFlag = true, () => me.DeadFlag = false),
            ("the character mounts", () => Set("touchRiding", true), null),       // what the frame before knew: any other value is a change
            ("the field changes", () => Set("touchField", -1), null),
            ("the options change", () => Settings.TouchKeepPage = !Settings.TouchKeepPage, () => Settings.TouchKeepPage = !Settings.TouchKeepPage),
            ("the controls go off", () => Settings.TouchMode = TouchOptions.Mode.Off, () => Settings.TouchMode = TouchOptions.Mode.On),
            ("the set leaves the button", () => SetPlaces.Clear(SetAction), () => SetPlaces.Put(SetAction, slot)),
            ("the character has no set", () => Call("FeedCompactConfigs", new List<SkillMacroTab>(), true), () => Call("FeedCompactConfigs", new List<SkillMacroTab> { new("First", SetAction, skills.Take(2).ToList()) }, true)),
        };
        foreach (var (what, away, back) in ways)
        {
            Finger(0, at, true);
            yield return Settle(HoldWait);
            Check(SetHeld(), $"{what}: the set is not held before");
            away();
            yield return Settle(400);
            bool still = SetHeld();
            back?.Invoke();
            yield return Settle(700);
            bool again = SetHeld();
            Finger(0, at, false);
            yield return 6;
            bool after = SetHeld();
            var keys = (TouchKeys)typeof(HudScene).GetField("touchKeys", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null);
            int left = Enumerable.Range(0, TouchKeys.Sources).Count(i => keys.KeyOf(i) != 0);
            Say($"{what}: held {still}, back {again}, finger up {after}, {left} keys down");
            Check(!still, $"{what}: the set stays held");
            Check(!again, $"{what}: the set is held again without a new touch");
            Check(!after && left == 0, $"{what}: the finger is up and the set is held, {left} keys down");
            Finger(0, at, true);
            yield return Settle(HoldWait);
            Check(SetHeld(), $"{what}: the next touch does not hold the set");
            Finger(0, at, false);
            yield return 6;
            Check(!SetHeld(), $"{what}: the next touch stays held");
        }

        long idle = Measure(2000);
        Check(idle == 0, $"idle with a set on a button, 2000 ticks allocate {idle} B");
        // a skill put on the slot takes the button back
        SetPlaces.Uncover(slot);
        yield return Settle(500);
        Check(shown.Set == 0 && Settings.TouchSetPlace(0) == 0, "the set keeps a button that got a skill");
        Shot("sets-gone");
        yield return 1;
    }

    /// <summary>A flick of a second finger from a place, as <see cref="TurnPage"/>'s.</summary>
    void TurnPageBy(int finger, int place)
    {
        var from = new Vector2(layout.X((TouchButton)place), layout.Y((TouchButton)place));
        var away = (from - new Vector2(layout.PivotPxX, layout.PivotPxY)).Normalized();
        var along = (layout.Mirrored ? new Vector2(away.Y, -away.X) : new Vector2(-away.Y, away.X)) * 8f * layout.PxPerMm;
        Finger(finger, from, true);
        Drag(finger, from + along);
        Finger(finger, from + along, false);
    }
}
