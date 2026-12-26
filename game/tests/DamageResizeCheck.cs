using System;
using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/damage_resize.tscn): a window resize makes the floating damage numbers again at the new viewport
/// scale (GFxManager::ResizeMovies, gfxmovie.cpp:146), not only the pooled nodes. It floats two numbers, resizes the text to a
/// window with another UiScale, and fails when a floating number was not built at the new scale, when the count changed, or when
/// a resize to the same scale rebuilt anything. The nodes themselves are read (<see cref="DamageText.ClipLooks"/>): after the
/// resize each floating number's ani and every glyph of its number are built at the new UiScale, the number sits in the new ani,
/// the glyph count is the same, and the clip keeps its frame, its shown state and its container. Quits with 0 when all hold, else 1.
/// </summary>
public partial class DamageResizeCheck : Node
{
    int frame, failures;
    DamageText d;

    void Fail(string what) { failures++; GD.Print("damage resize: FAIL " + what); }

    static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;

    public override void _Process(double delta)
    {
        frame++;
        if (frame == 2)
        {
            Settings.OriginalInventory = true;      // the nodes are what is read here
            var assets = new UiAssets(PackSet.Shared(Settings.DataDir));
            var constants = Ms2.Ui.FeatureElements.Constants(assets.Packs);
            d = new DamageText(assets, constants, new Vector2(1280, 720));
            AddChild(d);
            d.FloatForCheck();
            d.FloatForCheck();
            var (live, at) = d.LiveClips();
            GD.Print($"damage resize: {live} floating, {at} at the scale");
            if (live != 2 || at != 2) Fail($"before the resize: {live} floating, {at} at the scale");
            d.Resize(new Vector2(1280, 720));
            (live, at) = d.LiveClips();
            if (live != 2 || at != 2) Fail($"a resize to the same scale: {live} floating, {at} at the scale");
            // placed numbers that have played a while: shown, past frame 0
            d.ShowAtFrameForCheck(5);
            var before = new System.Collections.Generic.List<DamageText.ClipLook>();
            d.ClipLooks(before);
            float u0 = UiScale.For(new Vector2(1280, 720)), u1 = UiScale.For(new Vector2(2560, 1440));
            if (u0 == u1) Fail($"the two windows give the same UiScale {u0}");
            foreach (var b in before)
                if (!Near(b.AniScale, u0) || !Near(b.GlyphScaleMin, u0) || !Near(b.GlyphScaleMax, u0) || b.Glyphs == 0 || !b.NumberInAni)
                    Fail($"before the resize: {b}, not built at {u0}");
            d.Resize(new Vector2(2560, 1440));
            (live, at) = d.LiveClips();
            GD.Print($"damage resize: after the resize {live} floating, {at} rebuilt at the new scale");
            if (live != 2) Fail($"the resize changed the floating numbers: {live}");
            if (at != live) Fail($"{live - at} floating numbers keep the old scale");
            var after = new System.Collections.Generic.List<DamageText.ClipLook>();
            d.ClipLooks(after);
            if (after.Count != before.Count) Fail($"{after.Count} clip looks after the resize, {before.Count} before");
            for (int i = 0; i < Math.Min(before.Count, after.Count); i++)
            {
                var (b, a) = (before[i], after[i]);
                GD.Print($"damage resize: clip {i} ani {b.AniScale:0.###} -> {a.AniScale:0.###}, glyphs {b.Glyphs} at {b.GlyphScaleMin:0.###} -> {a.Glyphs} at {a.GlyphScaleMin:0.###}..{a.GlyphScaleMax:0.###}, frame {b.Frame} -> {a.Frame}, shown {b.Shown} -> {a.Shown}");
                if (!Near(a.AniScale, u1)) Fail($"clip {i}: the ani is built at {a.AniScale}, not the new {u1}");
                if (!Near(a.GlyphScaleMin, u1) || !Near(a.GlyphScaleMax, u1)) Fail($"clip {i}: glyphs built at {a.GlyphScaleMin}..{a.GlyphScaleMax}, not the new {u1}");
                if (a.Glyphs != b.Glyphs) Fail($"clip {i}: {a.Glyphs} glyphs, {b.Glyphs} before");
                if (!a.NumberInAni) Fail($"clip {i}: the number is not in the new ani");
                if (a.Frame != b.Frame) Fail($"clip {i}: at frame {a.Frame}, {b.Frame} before");
                if (a.Shown != b.Shown || a.Container != b.Container) Fail($"clip {i}: shown {a.Shown} in {a.Container?.Name}, was {b.Shown} in {b.Container?.Name}");
            }
        }
        else if (frame == 4)
        {
            GD.Print($"damage resize: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
            GetTree().Quit(failures == 0 ? 0 : 1);
        }
    }
}
