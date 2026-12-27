using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>--part signs: what moves on the native map and where its choices' names stand. The names of the map's views stand in the
/// middle before, while and after they are chosen; the fortress's name stands in the middle of its field; the radar turns while the map
/// follows the fortress; the flag falls with every choice of a field.</summary>
public partial class WorldMapWindowDriver
{
    const string FortressBox = "UIWorldMapDialog_fla.RadarButtonBox_33";

    static T Inner<T>(object of, string name) => (T)of.GetType().GetField(name, Private)!.GetValue(of);

    async Task CheckSigns()
    {
        foreach (int size in new[] { 100, 150 })
        {
            Settings.TextSize = size;
            await OpenFresh(false);
            // the fortress shows once its quest is rewarded
            Map.QuestRewarded = _ => true;
            Map.OnCallback("onChangeWorld", new object[] { 102 });
            await Away(); await Drawn();
            Check(Win.FortressShown, "the fortress is on the map");
            await CheckModeNames(size);
            await CheckFortressName(size);
            if (size == 100) { await CheckRadar(); await CheckFlag(); }
            await CloseWindow();
        }
        Settings.TextSize = 100;
    }

    async Task<Image> Screenshot(string name)
    {
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var all = GetViewport().GetTexture().GetImage();
        all.Convert(Image.Format.Rgb8);
        if (shotDir != null) all.SavePng(Path.Combine(shotDir, $"signs-{name}.png"));
        return all;
    }

    async Task CheckModeNames(int size)
    {
        float loose = (float)(Loose * Math.Max(1, Unit));
        async Task<List<Rect2>> Names(string when)
        {
            await Away(); await Seconds(0.5);
            using var all = await Screenshot($"modes-{size}-{when}");
            var ink = new DrawnInk(all);
            var found = new List<Rect2>();
            for (int i = 0; i < WorldMapState.Modes; i++)
            {
                var (x, y, _, h) = Win.Box(new(WorldMapSpot.Mode, i));
                var part = Screen(Units(x + 28, y + 3, 119, h - 6));
                var box = ink.Box(part, 90) ?? default;
                found.Add(box);
                float off = box.GetCenter().Y - At(0, y + 24).Y;
                GD.Print($"world map window signs: text {size}, {when}, view {i}: name {box}, {off:+0.0;-0.0;0.0} from the middle");
                Check(box.Size.X > 0 && Math.Abs(off) <= 2 * loose, $"text {size}, {when}: the name of view {i} is {off:F1} pixels off the middle");
            }
            return found;
        }
        var first = await Names("opened");
        for (int chosen = 1; chosen <= WorldMapState.Modes; chosen++)
        {
            int mode = chosen % WorldMapState.Modes;
            await Click(On(WorldMapSpot.Mode, mode));
            var now = await Names("chosen" + mode);
            for (int i = 0; i < now.Count; i++)
                Check((now[i].GetCenter() - first[i].GetCenter()).Abs() is { } by && by.X <= loose && by.Y <= loose, $"text {size}: the name of view {i} moves by {by} when {mode} is chosen");
        }
        // the game's window gets another size while the map is open
        var was = GetWindow().Size;
        foreach (var to in new[] { new Vector2I(1280, 720), new Vector2I(1600, 900), was })
        {
            ScreenMode.ApplyRequest(new WindowRequest(false, false, to.X, to.Y));
            await Seconds(0.5);
            loose = (float)(Loose * Math.Max(1, Unit));
            await Names($"at{to.X}");
        }
    }

    async Task CheckFortressName(int size)
    {
        var field = ((WorldMapCanvas)Movie.View.Native).pics.Get(FortressBox).Texts.Single(t => t.Name == "textField").Rect;
        using var all = await Screenshot("fortress-" + size);
        var part = Units(27 + field.Position.X, 847 + field.Position.Y, field.Size.X, field.Size.Y);
        var box = new DrawnInk(all).Box(Screen(part), 90) ?? default;
        float off = box.GetCenter().Y - At(0, part.GetCenter().Y).Y;
        GD.Print($"world map window signs: text {size}: the fortress's name {box} in {Screen(part)}, {off:+0.0;-0.0;0.0} from the middle");
        Check(box.Size.X > 0 && Math.Abs(off) <= 2 * Loose * Math.Max(1, Unit), $"text {size}: the fortress's name is {off:F1} pixels off the middle of its field");
    }

    /// <summary>The radar alone: the map behind it moves too and is taken away for the pictures.</summary>
    async Task CheckRadar()
    {
        var map = Inner<DrawLayer>(Movie.View.Native, "view").Id;
        async Task<int> Moves(string when)
        {
            await Away(); await Seconds(0.8);
            RenderingServer.CanvasItemSetVisible(map, false);
            await Frames(2);
            using var a = await Screenshot($"radar-{when}-1");
            await Seconds(0.25);
            using var b = await Screenshot($"radar-{when}-2");
            RenderingServer.CanvasItemSetVisible(map, true);
            var (x, y, w, h) = Win.Box(new(WorldMapSpot.Fortress));
            var part = Screen(Units(x, y, w, h));
            int n = 0;
            for (int py = part.Position.Y; py < part.End.Y; py++)
                for (int px = part.Position.X; px < part.End.X; px++)
                {
                    Color p = a.GetPixel(px, py), q = b.GetPixel(px, py);
                    if (Math.Max(Math.Abs(p.R - q.R), Math.Max(Math.Abs(p.G - q.G), Math.Abs(p.B - q.B))) > Level / 255f) n++;
                }
            GD.Print($"world map window signs: {n} of {part.Area} pixels of the radar move, {when}");
            return n;
        }
        Check(!Win.Following && await Moves("still") == 0, "the radar stands still while nothing is followed");
        await Click(On(WorldMapSpot.Fortress));
        Check(Win.Following && await Moves("following") > 100, "the radar turns while the map follows the fortress");
        await Click(On(WorldMapSpot.Fortress));
        Check(!Win.Following && await Moves("after") == 0, "the radar stops with it");
    }

    async Task CheckFlag()
    {
        var ring = Inner<NativeWindowCanvas.Part>(((WorldMapCanvas)Movie.View.Native).Map, "ring");
        var free = Win.Fields.Where(f => !f.Sealed && !f.Flies).Select(f => (Field: f, At: Win.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2)))
            .Where(f => f.At.X is > 400 and < 1100 && f.At.Y is > 350 and < 800 && Win.HitTest(f.At.X, f.At.Y) is { Part: WorldMapSpot.Map, Mark: MapMark.None, Index: >= 0 }).Take(2).Select(f => f.Field).ToList();
        Check(free.Count == 2, "two fields to choose");
        foreach (var (f, what) in new[] { (free[0], "a field"), (free[1], "another field"), (free[1], "the same field again") })
        {
            // more than two clicks' time after the one before
            await Seconds(1.2);
            var at = Win.View.WindowPoint(f.X + f.Width / 2, f.Y + f.Height / 2);
            await Click(At(at.X, at.Y));
            int early = ring.Frame;
            await Seconds(0.1);
            using (await Screenshot("flag-" + what.Replace(' ', '-'))) { }
            await Seconds(1);
            GD.Print($"world map window signs: {what}: the flag's picture {early} at the click, {ring.Frame} later");
            Check(f.Marked && early < 6 && ring.Frame >= 13, $"the flag falls on {what}: picture {early} at the click, {ring.Frame} later");
        }
    }
}
