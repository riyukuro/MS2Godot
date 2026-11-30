using System;
using System.Collections.Generic;
using Godot;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using Ms2Godot.World;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/screen_mask.tscn) of the black fade a trigger sets with a one-time effect (SetOnetimeEffect,
/// the OneTimeEffect packet 0xF1), on the wizard tutorial's cut scene: Eff_CameraMasking_FastFadeIn (a screenMasking effect:
/// fade start 0.1 s, hold 1 s, fade end 3 s, looping) added with id 1, removed by the same id later.
/// What the player should see: the picture goes black within 0.1 s of the add and stays black while the effect is on (a loop
/// holds), then the remove fades the black out over its 3 s fade end (CScreenEffectBase::vfunc_3, posteffectparam.cpp:300) and
/// the screen is clear and the effect gone after it. The mask is a full-screen picture on a canvas layer over the 3D view
/// and under the HUD (layer 2 of 10).
/// Frames are stepped by hand at 60 per second. Needs MS2_DATA and MS2_NIFXML (or local.cfg). Quits with 0 when it holds, else 1.
/// </summary>
public partial class ScreenMaskCheck : Node
{
    const string Fade = "BG/Common/ScreenMask/Eff_CameraMasking_FastFadeIn.xml";
    const double Frame = 1.0 / 60;
    readonly List<string> fails = new();

    public override void _Ready()
    {
        try { Check(); }
        catch (Exception e) { fails.Add(e.ToString()); }
        GD.Print($"screen mask check: {(fails.Count == 0 ? "OK" : "FAIL\n  " + string.Join("\n  ", fails))}");
        GetTree().Quit(fails.Count == 0 ? 0 : 1);
    }

    static TextureRect Rect(Node mask) => mask?.FindChild("ScreenMaskLayer", false, false)?.GetChild(0) as TextureRect;

    void Check()
    {
        var packs = PackSet.Shared(Settings.DataDir);
        var builder = new ModelBuilder(ModelBuilder.SharedSpec(Settings.NifXml), packs);
        var service = new RegionSkills(packs, builder);
        AddChild(service);
        if (!service.Has(Fade)) { fails.Add("no effect " + Fade); return; }

        service.OneTime.Apply(1, true, Fade, service);
        var mask = service.FindChild("ScreenMask", false, false);
        if (mask == null) { fails.Add("the add made no screen mask: the black fade is never drawn"); return; }
        var rect = Rect(mask);
        if (rect == null) { fails.Add("the mask has no picture"); return; }
        if (mask.FindChild("ScreenMaskLayer", false, false) is CanvasLayer l && l.Layer is < 1 or >= 10) fails.Add($"canvas layer {l.Layer} is not over the 3D view and under the HUD");
        if (rect.Visible) fails.Add("the mask shows before its first frame");

        double t = 0;
        void Step(double to) { while (t < to - 1e-9) { t += Frame; mask._Process(Frame); } }
        Step(0.05);
        if (!rect.Visible || rect.SelfModulate.A is <= 0.2f or >= 0.95f) fails.Add($"halfway into the fade start: visible {rect.Visible}, alpha {rect.SelfModulate.A}");
        Step(0.2);
        if (!rect.Visible || rect.SelfModulate.A < 0.99f) fails.Add($"after the fade start: alpha {rect.SelfModulate.A}, not black");
        foreach (double at in new[] { 1.0, 3.0, 8.0 })
        {
            Step(at);
            if (!IsInstanceValid(mask) || mask.IsQueuedForDeletion()) { fails.Add($"the mask is gone at {at} s while the effect is on"); return; }
            if (!rect.Visible || rect.SelfModulate.A < 0.99f) fails.Add($"at {at} s alpha {rect.SelfModulate.A}: a looping fade holds black");
        }

        // the trigger's remove of the same id: a fade out over the fade end, not an instant clear and not a stuck black
        service.OneTime.Apply(1, false, "", service);
        if (!IsInstanceValid(mask) || mask.IsQueuedForDeletion()) { fails.Add("the remove took the mask away at once, without its fade out"); return; }
        double removed = t;
        Step(removed + 0.1);
        if (rect.SelfModulate.A < 0.99f) fails.Add($"0.1 s into the fade out the alpha is already {rect.SelfModulate.A}");
        Step(removed + 1.5);
        float expected = 1f - (MathF.Exp(2.5f) - 1f) / 147.41316f;
        if (MathF.Abs(rect.SelfModulate.A - expected) > 0.02f) fails.Add($"halfway through the fade out alpha {rect.SelfModulate.A}, not {expected}");
        Step(removed + 2.97);   // the exp curve is slow, then fast: 0.05 left at 99 % of the fade end
        if (rect.SelfModulate.A > 0.1f) fails.Add($"near the fade end alpha {rect.SelfModulate.A}, not clear");
        Step(removed + 3.1);
        if (rect.Visible) fails.Add("black still shows after the fade out");
        if (IsInstanceValid(mask) && !mask.IsQueuedForDeletion()) fails.Add("the mask stays after its fade out");

        // a remove of an id that was never added does nothing
        service.OneTime.Apply(7, false, "", service);
    }
}
