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
        // only the window's own: another movie on the screen reads its pictures at once, which is not this window's doing
        var own = layers.SelectMany(l => l.Pages).ToHashSet();
        foreach (string entry in images.Keys.Cast<string>().ToList()) if (assets.ImageFile(entry) is { } t && own.Contains(t)) images.Remove(entry);
        var kept = images.Keys.Cast<string>().ToHashSet();
        int read = assets.ImagesRead, decodes = assets.ImageDecodes, waited = 0;
        Of<IDrawn>("drawn").MarkAll();
        canvas.SetProcess(true);
        await frames(2);
        for (; waited < 600 && !canvas.IconsShown; waited++) await frames(1);
        await frames(2);
        check(canvas.IconsShown, $"{what}: every icon arrives");
        check(assets.ImagesRead > read, $"{what}: the readers read the icons");
        // a picture that came meanwhile and is on none of the window's layers is another movie's: the portrait beside a passer-by's words
        int itself = assets.ImageDecodes - decodes;
        var others = itself == 0 ? new() : images.Keys.Cast<string>().Where(e => !kept.Contains(e)).ToList().Where(e => assets.ImageFile(e) is not { } t || !layers.Any(l => l.Pages.Contains(t))).ToList();
        if (itself > 0) GD.Print($"   icons {what}: the main thread read {itself}, for others {string.Join(" ", others)}");
        check(itself <= others.Count, $"{what}: the main thread read {itself - others.Count} icons itself");
        var after = Drawn();
        GD.Print($"   icons {what}: {before.Count} slots with one, {after.Count} after they were read again ({assets.ImagesRead - read} read, {waited} frames)");
        check(before.Count >= least, $"{what}: only {before.Count} slots have an icon");
        check(before.SequenceEqual(after), $"{what}: the layers {string.Join(" ", before.Except(after))} lost their icon");
    }
}
