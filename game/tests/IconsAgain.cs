using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using Ms2.Ui.Hud;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>The icons of an open native window when none of them is in memory: each comes from the readers and is drawn where it was.</summary>
static class IconsAgain
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    /// <summary>Draws the window again as if its icons had never been shown, and compares the slots that have one; <paramref name="least"/>: so many are there.</summary>
    public static async Task Check(MovieDialog movie, UiAssets assets, string what, int least, Func<int, Task> frames, Action<bool, string> check)
    {
        var canvas = movie.View.FindChildren("*", "", true, false).OfType<NativeWindowCanvas>().FirstOrDefault();
        check(canvas != null, $"{what}: the window's canvas is found");
        if (canvas == null) return;
        T Of<T>(string field) => (T)typeof(NativeWindowCanvas).GetField(field, Private)!.GetValue(canvas);
        var layers = Of<List<DrawLayer>>("layers");
        var images = (IDictionary)typeof(UiAssets).GetField("images", Private)!.GetValue(assets)!;
        List<int> Drawn()
        {
            var icons = images.Keys.Cast<string>().ToList().Select(e => assets.ImageFile(e)).Where(t => t != null).ToHashSet();
            return Enumerable.Range(0, layers.Count).Where(i => layers[i].Pages.Any(icons.Contains)).ToList();
        }
        var before = Drawn();
        int read = assets.ImagesRead, decodes = assets.ImageDecodes, waited = 0;
        images.Clear();
        Of<IDrawn>("drawn").MarkAll();
        canvas.SetProcess(true);
        await frames(2);
        for (; waited < 600 && !canvas.IconsShown; waited++) await frames(1);
        await frames(2);
        check(canvas.IconsShown, $"{what}: every icon arrives");
        check(assets.ImagesRead > read, $"{what}: the readers read the icons");
        check(assets.ImageDecodes == decodes, $"{what}: the main thread read {assets.ImageDecodes - decodes} icons itself");
        var after = Drawn();
        GD.Print($"   icons {what}: {before.Count} slots with one, {after.Count} after they were read again ({assets.ImagesRead - read} read, {waited} frames)");
        check(before.Count >= least, $"{what}: only {before.Count} slots have an icon");
        check(before.SequenceEqual(after), $"{what}: the layers {string.Join(" ", before.Except(after))} lost their icon");
    }
}
