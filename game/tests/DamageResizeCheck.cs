using Godot;
using Ms2.Formats.Pack;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/damage_resize.tscn): a window resize makes the floating damage numbers again at the new viewport
/// scale (GFxManager::ResizeMovies, gfxmovie.cpp:146), not only the pooled nodes. It floats two numbers, resizes the text to a
/// window with another UiScale, and fails when a floating number was not built at the new scale, when the count changed, or when
/// a resize to the same scale rebuilt anything. Quits with 0 when all hold, else 1.
/// </summary>
public partial class DamageResizeCheck : Node
{
    int frame, failures;
    DamageText d;

    void Fail(string what) { failures++; GD.Print("damage resize: FAIL " + what); }

    public override void _Process(double delta)
    {
        frame++;
        if (frame == 2)
        {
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
            d.Resize(new Vector2(2560, 1440));
            (live, at) = d.LiveClips();
            GD.Print($"damage resize: after the resize {live} floating, {at} rebuilt at the new scale");
            if (live != 2) Fail($"the resize changed the floating numbers: {live}");
            if (at != live) Fail($"{live - at} floating numbers keep the old scale");
        }
        else if (frame == 4)
        {
            GD.Print($"damage resize: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
            GetTree().Quit(failures == 0 ? 0 : 1);
        }
    }
}
