// The "options" scene of BeforeAfter: the graphics card's time alone in the first town with every graphics option switched one
// at a time from what a fresh install has, each between two windows of the untouched settings (prices are taken against the
// two windows around it, so a change of the card's clock or of the other work on the PC does not count for an option).
//   MS2_BA_OPTIONS=msaa,shadow   only the options whose name starts with one of these
//   MS2_BA_OPT_S=5               seconds per window
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Ms2.Formats.Options;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

public sealed partial class BeforeAfter
{
    static KeyValuePair<string, T>[] One<T>(string key, T value) => new[] { new KeyValuePair<string, T>(key, value) };

    partial void OptionScene(ref IEnumerable<Func<bool>> scene) => scene = OptionWindows();

    IEnumerable<Func<bool>> OptionWindows()
    {
        var own = new ExperimentalOptions();
        var root = GetTree().Root;
        GameOption.Graphic G() => GameOptions.Current.GraphicOption;
        var list = new List<(string Name, bool Reload, Action On, Action Off)>();
        void Add(string name, Action on, Action off, bool reload = false) => list.Add((name, reload, on, off));
        void Multi(int index, string name) => Add(name, () => RendererSettings.ApplyMultisample(root, GraphicOptionTable.GetMultisampleValue(index)),
            () => RendererSettings.ApplyMultisample(root, 0));
        Multi(1, "msaa_2x"); Multi(2, "msaa_4x");
        int shadow0 = G().ShadowLevel;
        foreach (int level in new[] { 0, 1, 3 })
            Add("shadow_" + level, () => { G().ShadowLevel = level; Field.Active?.ApplyShadowLevel(level); }, () => { G().ShadowLevel = shadow0; Field.Active?.ApplyShadowLevel(shadow0); });
        // the sun's map: how it is read (the engine's filter: 3 = 8 samples, 2 = 4, 0 = 1 with the card's own 2x2 blend) and how
        // large it is, the filter's disk kept at the same width in the world
        var suns = root.FindChildren("*", nameof(DirectionalLight3D), true, false).OfType<DirectionalLight3D>().Where(l => l.ShadowEnabled && l.IsVisibleInTree()).ToList();
        var blur0 = suns.ToDictionary(l => l, l => l.ShadowBlur);
        const string boxKey = "rendering/lights_and_shadows/directional_shadow/box_filter";
        var box0 = ProjectSettings.GetSetting(boxKey, false);
        // the rows measure the map fitted to the view; a build that holds it to the client's box (Field.PlaceSunBox) has the box in
        // "base", and gets it back after each row
        const string qualityKey = "rendering/lights_and_shadows/directional_shadow/soft_shadow_filter_quality";
        bool fixedBox = Field.Active?.SunBoxOn == true;
        var cam = root.GetCamera3D();
        float fitTexel = Field.SunShadowTexel(cam.Fov, root.GetVisibleRect().Size.Aspect(), cam.Near, suns.Count > 0 ? Math.Min(cam.Far, suns[0].DirectionalShadowMaxDistance) : 4000f, 4096);
        Say($"sun_box {fixedBox} filter {box0} blur {(suns.Count > 0 ? suns[0].ShadowBlur : 0f):F3} fit_texel {fitTexel:F3}");
        void Sun(string name, int quality, float radius, int atlas, bool box = false) => Add("sun_" + name, () =>
        {
            ProjectSettings.SetSetting(boxKey, box);   // the engine reads it as the quality is set
            RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)quality);
            RenderingServer.DirectionalShadowAtlasSetSize(atlas, true);
            foreach (var l in suns)
            {
                if (fixedBox) RenderingServer.Singleton.Call("light_directional_set_shadow_fixed_box", l.GetBase(), false, Vector3.Zero, 0f, 0f);
                l.ShadowBlur = (box ? 2.93f : 2.6f) / (radius * fitTexel * 4096f / atlas);
            }
        }, () =>
        {
            ProjectSettings.SetSetting(boxKey, box0);
            RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)(int)ProjectSettings.GetSetting(qualityKey, 2));
            RenderingServer.DirectionalShadowAtlasSetSize(fixedBox ? 2048 : 4096, true);
            foreach (var l in suns) l.ShadowBlur = blur0[l];
            if (fixedBox) typeof(Field).GetField("sunBoxOn", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(Field.Active, false);
        });
        Sun("16_samples", 4, 3, 4096); Sun("8_samples", 3, 2, 4096); Sun("4_samples", 2, 2, 4096); Sun("1_sample", 0, 1, 4096);
        Sun("box_map_4096", 3, 2, 4096, true); Sun("box_map_2048", 3, 2, 2048, true);
        Sun("map_2048", 4, 3, 2048); Sun("map_2048_8_samples", 3, 2, 2048); Sun("map_2048_4_samples", 2, 2, 2048); Sun("map_2048_1_sample", 0, 1, 2048);
        // the map still read by every pixel, but nothing drawn into it: the camera's layers keep the meshes, the sun's caster mask none
        var casters0 = suns.ToDictionary(l => l, l => l.ShadowCasterMask);
        Add("sun_map_empty", () => { foreach (var l in suns) l.ShadowCasterMask = 0; }, () => { foreach (var l in suns) l.ShadowCasterMask = casters0[l]; });
        void Hdr(bool on) { G().DisplayHdr = on; Field.Active?.ApplyHdr(G()); }
        void Shimmer(bool on) { G().DisplayShimmer = on; Field.Active?.ApplyShimmer(G()); }
        Add("hdr_on", () => Hdr(true), () => Hdr(false));
        Add("hdr_and_shimmer_on", () => { Hdr(true); Shimmer(true); }, () => { Shimmer(false); Hdr(false); });
        int effect0 = G().EffectStep, quality0 = G().Quality;
        Add("effects_1", () => { G().EffectStep = 1; Ms2.Formats.World.EffectLod.Set(1); }, () => { G().EffectStep = effect0; Ms2.Formats.World.EffectLod.Set(effect0); }, true);
        Add("quality_0", () => G().Quality = 0, () => G().Quality = quality0, true);
        int Int(string key) => own.GetInt(key);
        void Ints(string key, string name, int value) { int before = Int(key); Add(name, () => own.SaveInts(One(key, value)), () => own.SaveInts(One(key, before))); }
        Ints("anisotropic", "anisotropic_off", 0); Ints("anisotropic", "anisotropic_16x", 16);
        Ints("screen_aa", "screen_aa_smaa", RenderFilterOptions.ScreenAaSmaa); Ints("screen_aa", "screen_aa_fxaa", RenderFilterOptions.ScreenAaFxaa);
        Ints("view_distance", "view_distance_200", 200); Ints("view_distance", "view_distance_max", ViewDistanceOptions.UnlimitedPercent);
        string fsr0 = own.GetChoiceValue("fsr");
        foreach (string level in new[] { "quality", "performance" })
            Add("fsr_" + level, () => own.SaveChoiceValues(One("fsr", level)), () => own.SaveChoiceValues(One("fsr", fsr0)));
        void Switch(string key, bool reload) { bool before = own.Get(key); Add(key + (before ? "_off" : "_on"), () => own.Save(One(key, !before)), () => own.Save(One(key, before)), reload); }
        Switch("ui_native_res", false);
        Switch("day_night", true); Switch("rt_shadows", true); Switch("rt_ao", true);
        // what the opaque pass is made of: a quarter of the pixels (what stays is vertices and state), the field's materials
        // without their light, the field's point lights off, no texture finer than its fourth mip (texture bandwidth)
        var scale0 = root.Scaling3DScale; var mode0 = root.Scaling3DMode;
        Add("gpu_quarter_pixels", () => { root.Scaling3DMode = Viewport.Scaling3DModeEnum.Bilinear; root.Scaling3DScale = 0.5f; }, () => { root.Scaling3DScale = scale0; root.Scaling3DMode = mode0; });
        Add("gpu_unshaded", () => root.DebugDraw = Viewport.DebugDrawEnum.Unshaded, () => root.DebugDraw = Viewport.DebugDrawEnum.Disabled);
        Add("gpu_overdraw", () => root.DebugDraw = Viewport.DebugDrawEnum.Overdraw, () => root.DebugDraw = Viewport.DebugDrawEnum.Disabled);
        float bias0 = root.TextureMipmapBias;
        Add("gpu_coarse_textures", () => root.TextureMipmapBias = 2f, () => root.TextureMipmapBias = bias0);
        // the count FieldLights sent last (the server gives a global value back in the editor only)
        float lights0 = (int)(typeof(FieldLights).GetField("published", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.GetValue(null) ?? 0);
        Say($"point_lights {lights0}");
        Add("gpu_no_point_lights", () => RenderingServer.GlobalShaderParameterSet("ms2_light_count", 0f), () => RenderingServer.GlobalShaderParameterSet("ms2_light_count", lights0));
        Add("hud_hidden", () => MovieLayerHost.Layers.SetHudHidden(true), () => MovieLayerHost.Layers.SetHudHidden(false));

        var only = Env("MS2_BA_OPTIONS").Split(',', StringSplitOptions.RemoveEmptyEntries);
        double s = double.Parse(Env("MS2_BA_OPT_S", "5"), CultureInfo.InvariantCulture);
        var g = G();
        Say($"options quality {g.Quality} shadow {g.ShadowLevel} effects {g.EffectStep} multisample {root.Msaa3D} hdr {g.DisplayHdr} shimmer {g.DisplayShimmer} anisotropic {Int("anisotropic")} " +
            $"screen_aa {Int("screen_aa")} view_distance {Int("view_distance")} fsr {fsr0} hdr_level_ok {Field.Active?.PostProcessOn} size {root.Size} raytracing {RtSunShadow.DeviceHasRayQuery()}");
        foreach (var l in suns) Say($"sun {l.Name} mode {l.DirectionalShadowMode} distance {l.DirectionalShadowMaxDistance} blur {l.ShadowBlur} atlas {ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/size", 4096)} filter {ProjectSettings.GetSetting("rendering/lights_and_shadows/directional_shadow/soft_shadow_filter_quality", 2)}");
        yield return For(4);
        int nr = 0;
        foreach (var o in list)
        {
            if (only.Length > 0 && !only.Any(x => o.Name.StartsWith(x, StringComparison.Ordinal))) continue;
            nr++;
            if (o.Reload)
            {   // both sides stand on a map just loaded
                foreach (var w in Reload(o.Name + "_before")) yield return w;
            }
            yield return For(1);
            BeginPasses(); yield return For(s); End($"base_{nr}a"); SayPasses($"base_{nr}a"); SayDraws($"base_{nr}a");
            o.On();
            if (o.Reload) foreach (var w in Reload(o.Name)) yield return w;
            yield return For(2);
            Shot("opt_" + o.Name);
            yield return For(0.5);
            BeginPasses(); yield return For(s); End($"opt_{nr}_{o.Name}"); SayPasses($"opt_{nr}_{o.Name}"); SayDraws($"opt_{nr}_{o.Name}");
            o.Off();
            if (o.Reload) foreach (var w in Reload(o.Name + "_after")) yield return w;
            yield return For(2);
            BeginPasses(); yield return For(s); End($"base_{nr}b"); SayPasses($"base_{nr}b"); SayDraws($"base_{nr}b");
        }
    }

    /// <summary>What the main view's last frame drew: the scene itself and the shadow maps, objects, draw calls and triangles.</summary>
    void SayDraws(string name)
    {
        var view = GetTree().Root.GetViewportRid();
        long Of(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo what) => (long)RenderingServer.ViewportGetRenderInfo(view, type, what);
        string Both(string label, RenderingServer.ViewportRenderInfoType type) => $"{label} objects {Of(type, RenderingServer.ViewportRenderInfo.ObjectsInFrame)} " +
            $"calls {Of(type, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} triangles {Of(type, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)}";
        Say($"draws {name} {Both("scene", RenderingServer.ViewportRenderInfoType.Visible)} {Both("shadow", RenderingServer.ViewportRenderInfoType.Shadow)}");
    }

    IEnumerable<Func<bool>> Reload(string name)
    {
        foreach (var w in Go(2000001, "reload_" + name)) yield return w;
        Hold();
        yield return For(3);
    }
}
