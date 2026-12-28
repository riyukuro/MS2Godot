using Godot;
using Ms2.Avm2.Flash;
using Ms2.Net.Packets;
using Ms2.Ui.Guide;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Spot = Ms2.Ui.Hud.NativeGuide.Spot;

namespace Ms2Godot.Tests;

/// <summary>The guide's lines, tip and arrows: on a phone clear of all the player holds, with a button for what a key does on a PC; an
/// arrow at a control of a window the engine draws, also after the screen's size changed; and in the other form at once when the
/// option is switched. How it looks beside the movie is notice_look's.</summary>
public partial class FieldTalkDriver
{
    MovieDialog GuideDialogNow => (MovieDialog)Get("guideEvent");

    Rect2 GuideRoom(double x, double y, double w, double h, double scale)
    {
        var (x0, y0) = GuideDialogNow.Host.Entity is AsDisplayObject e ? e.LocalToGlobal(x, y) : default;
        return OnScreen(GuideDialogNow, x0, y0, w * scale, h * scale);
    }
    Rect2 GuideBox(NativeGuide part, Spot spot) => part.PlaceOf(spot) is var b ? GuideRoom(b.X, b.Y, b.W, b.H, 1) : default;

    async Task Guides()
    {
        var c = hud.GuideEvent;
        c.ProjectWorld = static v => (v.X, v.Y);
        c.SystemSound = static _ => { };
        c.PlayVoiceAt = null;
        c.TipsWait = static () => false;
        Mode(false);
        await Seconds(.5);
        var said = NoticeLookDriver.TextsOf((UiAssets)Get("assets"));
        int[] Of(string kind) => [.. said[kind].OrderBy(i => c.GetGuideText((uint)i).Length)];
        int[] lines = Of("uiTutorial"), sums = Of("uiSummary"), tips = Of("uiTextTip"), words = Of("uiArrowDialog");

        foreach (var (name, id) in new[] { ("short", lines[0]), ("middle", lines[lines.Length / 2]), ("long", lines[^1]) })
        {
            c.ShowTutorial(1, id, true);
            await Seconds(1.5);
            await Judged("line-" + name);
            if (Phone && c.Native is { } part)
            {
                var skip = GuideBox(part, Spot.Skip);
                Check(skip.Size.Y >= 6.9f * Layout.PxPerMm, $"guide line {name}: the button that skips it is {skip.Size / Layout.PxPerMm} mm");
                Check(GuideBox(part, Spot.Line).Grow(3) is var plate && plate.Encloses(skip), $"guide line {name}: its button {skip} is not on its plate {plate}");
                Check(!c.Skipping, $"guide line {name}: it is skipped before the button is pressed");
                await Tap(skip.GetCenter());
                Check(c.Skipping, $"guide line {name}: the button does not skip it");
                await Seconds(.8);
                Check(!c.Skipping, $"guide line {name}: one press goes on skipping");
            }
            c.HideTutorial(1);
            await Seconds(1.2);
            Check(c.Native?.Shown == null, $"guide line {name}: it does not go");
        }
        if (Phone && c.Native != null) await BesideTimers(lines[lines.Length / 2]);
        foreach (var (name, id) in new[] { ("short", sums[0]), ("long", sums[^1]) })
        {
            c.ShowSummary(1, id);
            await Seconds(1.5);
            await Judged("panel-" + name);
            c.HideSummary(1);
            await Seconds(1.2);
        }
        foreach (var (name, id) in new[] { ("short", tips[0]), ("long", tips[^1]) })
        {
            c.QueueOrShowTextTip(1, id);
            await Seconds(1.6);
            await Judged("tip-" + name);
            if (c.Native is { ShownTip: not null } part)
            {
                var p = part.ClosePress;
                var close = GuideRoom(p.X, p.Y, p.W, p.H, 1);
                if (Phone) Check(Mathf.Min(close.Size.X, close.Size.Y) >= 6.9f * Layout.PxPerMm, $"guide tip {name}: its button is {close.Size / Layout.PxPerMm} mm");
                await Tap(close.GetCenter());
            }
            else Fail($"guide tip {name}: it does not show");
            await Seconds(1.2);
            Check(!c.IsTextTipShowing, $"guide tip {name}: its button does not close it");
        }
        // a line and a tip at once
        c.ShowTutorial(1, lines[^1], true);
        c.QueueOrShowTextTip(1, tips[^1]);
        await Seconds(1.6);
        using (var all = await Shot()) Save(all, "guide-both");
        // the option is switched meanwhile
        Mode(true);
        await Seconds(1);
        Check(c.Native == null && c.LineUp && c.IsTextTipShowing, "guide: the movie does not go on with the line and the tip");
        Mode(false);
        await Seconds(1.2);
        Check(c.Native is { Shown: not null, ShownTip: not null }, "guide: our drawing does not go on with the line and the tip");
        if (Phone)
        {
            // a window over the phone's screen: the line and the tip are away while it is open, and come again
            hud.OpenInventoryScripted();
            await Seconds(1.2);
            Check(GuideDialogNow.Folded, "guide: the line and the tip lie over the bag");
            hud.CloseAllDialogsScripted();
            await Seconds(1);
            Check(!GuideDialogNow.Folded && c.Native is { OnlyArrows: false, Shown: not null, ShownTip: not null }, "guide: the line and the tip do not come again after the bag");
        }
        c.HideTutorial(1);
        for (int i = 0; i < 5 && c.SkipTextTip(); i++) await Seconds(1.2);
        await Seconds(1);

        // at a control of a window
        string bag = Phone ? "m_itemOption" : "m_itemEnchant";
        if (Phone && Call(hud, "OfflineMe") is Ms2.Net.Packets.MyCharacter { Titles: { Count: 0 } titles })
        {
            // the bag shows a title only to a character that has one
            var names = ((Ms2.Ui.UiModel)Get("hudModel")).Tables;
            titles.Add((uint)Enumerable.Range(10000001, 5000).First(i => names.TitleName(i).Length > 0));
        }
        hud.OpenInventoryScripted();
        await Seconds(1.2);
        c.AddArrow(new GuideDialogArrow(7001, default, 0, 1, words[words.Length / 2], 0, "InventoryDialog", -1, [bag], [], "", 0));
        await Seconds(1);
        await At("the bag", "inventoryMovie", bag);
        var size = GetTree().Root.Size;
        if (!Phone)
        {
            GetTree().Root.Size = new Vector2I(1280, 720);
            await Seconds(1.5);
            await At("the bag in a smaller window", "inventoryMovie", bag);
            GetTree().Root.Size = size;
            await Seconds(1);
        }
        Mode(true);
        await Seconds(1.5);
        Check(c.Native == null && Get("inventoryMovie") is MovieDialog { Host.Entity: not null }, "guide: the movies do not go on with the arrow");
        Mode(false);
        await Seconds(1.5);
        await At("the bag again", "inventoryMovie", bag);
        if (Phone)
        {
            // the character's window is a half of the phone's bag, and only that one is asked for
            c.ReleaseArrow(7001);
            c.AddArrow(new GuideDialogArrow(7001, default, 0, 1, words[words.Length / 2], 0, "MyInfoDialog", -1, ["m_title"], ["MyInfoDialog"], "", 0));
            await Seconds(1);
            await At("the title in the bag", "inventoryMovie", "m_title");
        }
        // an arrow at one of its tabs names no window: its kind says which
        c.ReleaseArrow(7001);
        c.AddArrow(new GuideDialogArrow(7002, default, 0, 1, 0, 0, "", -1, ["misc"], [], "inventoryTab", 0));
        await Seconds(1);
        Check(c.Native?.Arrows.Any(a => a.Seen) == true, "guide: no arrow at the bag's tab");
        hud.CloseAllDialogsScripted();
        await Seconds(1);
        Check(c.Native?.Arrows.All(a => !a.Seen) == true, "guide: the arrow stays when its window has gone");
        c.ReleaseArrow(7002);
        await Seconds(.5);
        Check(c.Native is { Any: false }, "guide: something is left at the end");

        // a dungeon's guide speaks while the room's clock or bar stands at the same edge: whichever came first, both are to be read
        async Task BesideTimers(int id)
        {
            foreach (var (kind, timer, face) in new[] { (RoomTimerMessage.TimerDialog, "timerDialog", NativeTimer.RoomFace), (RoomTimerMessage.TimerGauge, "timerGauge", NativeTimerGauge.Room) })
                foreach (bool first in new[] { true, false })
                {
                    string name = $"line-{timer}-{(first ? "first" : "after")}";
                    if (first) await Timer(kind);
                    c.ShowTutorial(1, id, true);
                    await Seconds(1.5);
                    if (!first) await Timer(kind);
                    await Judged(name);
                    var line = GuideBox(c.Native, Spot.Line);
                    if (Get(timer + "Movie") is MovieDialog { Host.Entity: AsDisplayObject e } m)
                    {
                        var (x, y) = e.LocalToGlobal(face.X, face.Y);
                        var box = OnScreen(m, x, y, face.W * e.scaleX, face.H * e.scaleY);
                        Say($"guide {name}: {box}, the line {line}");
                        Check(box.Size.X > 1f && !box.Intersects(line), $"guide {name}: the line {line} lies on {timer} {box}");
                    }
                    else Fail($"guide {name}: {timer} does not show");
                    c.HideTutorial(1);
                    await Timer(0);
                    await Seconds(1.2);
                }
        }

        async Task Timer(byte kind)
        {
            typeof(HudScene).GetMethod("RoomTimerPane", Private)!.Invoke(hud, null);
            ((RoomTimerManager)Get("roomTimer")).Dispatch(new RoomTimerMessage(kind == 0 ? RoomTimerMessage.Stop : RoomTimerMessage.Start) { Type = kind, Duration = 754_000 });
            await Seconds(.8);
        }

        async Task Judged(string name)
        {
            using (var all = await Shot()) Save(all, "guide-" + name);
            using var alone = await Drawn(GuideDialogNow);
            await Seconds(.3);
            var ink = Ink(alone);
            if (ink.Size.X == 0) { Fail($"guide {name}: nothing is drawn"); return; }
            Save(alone.GetRegion(ink), $"guide-{name}-alone");
            Say($"guide {name}: {ink}");
            if (!Phone) { Check(new Rect2(Vector2.Zero, GetViewport().GetVisibleRect().Size).Grow(1).Encloses(ink), $"guide {name}: {ink} leaves the screen"); return; }
            Check(c.Native is { Phone: true }, $"guide {name}: it has not a phone's form");
            // where the pane stands in the game: alone in the picture it may stand elsewhere
            Clear("guide " + name, GuideBox(c.Native, name.StartsWith("tip") ? Spot.Tip : Spot.Line), Settings.TextSize >= 150 && Layout.Height < 800 ? [Ms2.Ui.Touch.TouchHudPart.QuestStrip] : []);
        }

        async Task At(string where, string field, string control)
        {
            using (var all = await Shot()) Save(all, "guide-at-" + where.Replace(' ', '-'));
            var m = (MovieDialog)Get(field);
            var window = typeof(MovieDialog).GetField("native", Private)!.GetValue(m) as IGuidePlaces;
            if (window?.GuidePlace(control) is not { } p) { Fail($"guide at {where}: it has no {control}"); return; }
            if (c.Native?.Arrows.FirstOrDefault(a => a.Seen) is not { } arrow) { Fail($"guide at {where}: no arrow"); return; }
            var (x, y) = ((AsDisplayObject)m.Host.Entity).LocalToGlobal(p.X, p.Y);
            var target = OnScreen(m, x, y, p.Width, 4);
            var tip = GuideRoom(arrow.Target.Value.X, arrow.Target.Value.Y, 0, 0, 1).Position;
            float unit = GuideRoom(0, 0, 1, 1, 1).Size.X;
            Say($"guide at {where}: the control {target}, the arrow's tip {tip}");
            if (Phone) Check(c.Native.OnlyArrows, $"guide at {where}: a line or a tip may lie over the window");
            Check(target.Grow(6 * unit).HasPoint(tip), $"guide at {where}: the arrow's tip {tip} is not at the control {target}");
        }
    }
}
