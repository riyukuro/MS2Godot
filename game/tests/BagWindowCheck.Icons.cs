using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

public partial class BagWindowDriver
{
    /// <summary>What the slots showed in one frame: the icon each one's item has, and the pictures drawn there.</summary>
    readonly List<(string Step, int Slot, string Entry, Texture2D[] Pages)> iconFrames = new();

    /// <summary>Follows the slots for some frames; gives in how many of them an icon was still being read.</summary>
    async Task<int> FollowIcons(string step, BagCanvas canvas, int frames, bool untilShown = false)
    {
        var layers = (DrawLayer[])typeof(BagCanvas).GetField("slots", Private)!.GetValue(canvas)!;
        var win = (BagWindow)typeof(BagCanvas).GetField("win", Private)!.GetValue(canvas)!;
        int waiting = 0;
        for (int f = 0; f < frames; f++)
        {
            await Frames(1);
            if (win.Dirty) continue;        // changed by this frame's input, drawn later in it
            for (int i = 0; i < layers.Length; i++)
                if (layers[i].Pages.Count > 0) iconFrames.Add((step, i, win.Look(i).Empty ? null : As3View.PackImage(win.Look(i).Icon), layers[i].Pages.ToArray()));
            if (!canvas.IconsShown) waiting++;
            else if (untilShown && f > 12) break;
        }
        return waiting;
    }

    /// <summary>
    /// The icons of the full tab come from the readers: the main thread reads none, a slot shows its own icon or none, never
    /// another item's, the row after the page is there before a scroll shows it, and what is in memory is drawn at once.
    /// </summary>
    async Task CheckIcons(Vector2 tab, Vector2 otherTab, Vector2 slots)
    {
        var assets = Field<UiAssets>("assets");
        var canvas = Field<MovieDialog>("inventoryMovie").View.FindChildren("*", "", true, false).OfType<BagCanvas>().FirstOrDefault();
        Check(canvas != null, "the bag's canvas is found");
        if (canvas == null) return;
        var win = (BagWindow)typeof(BagCanvas).GetField("win", Private)!.GetValue(canvas)!;
        // as if no window had shown the tab yet: the earlier steps have
        ((System.Collections.IDictionary)typeof(UiAssets).GetField("images", Private)!.GetValue(assets)!).Clear();
        int decodes = assets.ImageDecodes, read = assets.ImagesRead;
        ulong began = Time.GetTicksUsec();
        var follow = FollowIcons("tab", canvas, 600, untilShown: true);
        await Click(tab);
        int first = await follow;
        GD.Print($"bag window: icons of a tab not seen before: {assets.ImagesRead - read} read, {first} frames until all were shown, {(Time.GetTicksUsec() - began) / 1000} ms with the click");
        Check(canvas.IconsShown, "every icon of the tab arrives");
        Check(assets.ImagesRead > read, "the readers read the tab's icons");
        Move(slots); await Seconds(0.5);                         // the row after the page is in
        int row = win.FirstRow;
        foreach (var (wheel, what) in new[] { (MouseButton.WheelDown, "the next row"), (MouseButton.WheelUp, "the row before") })
        {
            Button(wheel, true); Button(wheel, false);
            int late = await FollowIcons(what, canvas, 20);
            Check(late == 0, $"{what} has its icons in the frame that shows it ({late} frames without)");
            Check(win.FirstRow != row == (wheel == MouseButton.WheelDown), $"the wheel shows {what}");
        }
        Move(new Vector2(5, 5)); await Frames(2);
        await Click(otherTab); await Frames(3);
        follow = FollowIcons("again", canvas, 20);
        await Click(tab);
        Check(await follow == 0, "a tab seen before has its icons at once");
        Check(assets.ImageDecodes == decodes, $"the main thread read {assets.ImageDecodes - decodes} icons itself");

        var ofEntry = new Dictionary<Texture2D, string>();
        foreach (string entry in iconFrames.Select(x => x.Entry).Where(e => e != null).Distinct(StringComparer.OrdinalIgnoreCase))
            if (assets.ImageFile(entry) is { } t) ofEntry[t] = entry;
        int own = 0;
        foreach (var (step, slot, entry, pages) in iconFrames)
            foreach (var page in pages)
            {
                if (!ofEntry.TryGetValue(page, out string shown)) continue;     // a frame, a mark
                if (string.Equals(shown, entry, StringComparison.OrdinalIgnoreCase)) own++;
                else Check(false, $"{step}: slot {slot} shows {shown} for {entry}");
            }
        GD.Print($"bag window: {iconFrames.Count} drawn slots followed, {own} with their own icon, {ofEntry.Count} icons");
        Check(own > 0 && ofEntry.Count > 40, "the drawn icons are recognised");
        iconFrames.Clear();
    }
}
