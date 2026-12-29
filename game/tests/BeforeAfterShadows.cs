// The "shadows" scene of BeforeAfter: what the forms of the sun's shadow cost the graphics card, and what they draw. In
// Queenstown, Tria and a fight (42 monsters, 10 players, skill effects) every form runs MS2_BA_SHADOW_ROUNDS times (4) for
// MS2_BA_SHADOW_S seconds (3), every other round backwards, so the machine's load and the card's clock fall on all of them.
//   MS2_BA_SHADOW_FORMS=name,...  only these;  MS2_BA_SHADOW_AT=queenstown,tria,fight  only these places
// "ba pass <place>.<form>.<round>" holds the passes, "ba draws" the draws and triangles of the view and of the shadow map.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using Godot;
using Ms2.Formats.World;

namespace Ms2Godot.Tests;

public sealed partial class BeforeAfter
{
    partial void ShadowScenes(ref IEnumerable<Func<bool>> scene) => scene = ShadowForms();

    static T Of<T>(Field f, string name) => (T)typeof(Field).GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(f);

    /// <summary>A form: the client's level, the map's side, the engine's filter (3 the box, 0 one read), the least size of a map
    /// object that casts, whether anything casts, and the filter's half width in texels (0: as wide in the world as the client's).</summary>
    readonly record struct ShadowForm(string Name, int Level, int Atlas = 2048, int Filter = 3, float Least = 0f, bool Casters = true, float Half = 0f);

    static readonly ShadowForm[] AllForms =
    {
        new("real", 3), new("simple", 2), new("round_only", 1), new("none", 0),
        new("map_1024", 3, 1024), new("map_512", 3, 512), new("one_read", 3, Filter: 0), new("map_1024_one_read", 3, 1024, 0),
        new("least_100", 3, Least: 100), new("least_200", 3, Least: 200), new("least_400", 3, Least: 400), new("no_casters", 3, Casters: false),
        new("map_1024_soft", 3, 1024, Half: 1.5f), new("map_512_soft", 3, 512, Half: 1.5f), new("map_768_soft", 3, 768, Half: 1.5f), new("map_1024_least_100", 3, 1024, Least: 100, Half: 1.5f), new("map_1024_least_200", 3, 1024, Least: 200, Half: 1.5f),
    };

    void UseForm(ShadowForm f)
    {
        var field = CurrentField();
        GameOptions.Current.GraphicOption.ShadowLevel = f.Level;
        field.ApplyShadowLevel(f.Level);
        RenderingServer.DirectionalSoftShadowFilterSetQuality((RenderingServer.ShadowQuality)f.Filter);
        RenderingServer.DirectionalShadowAtlasSetSize(f.Atlas, true);
        var sun = Of<DirectionalLight3D>(field, "sunLight");
        // the filter's width in the world stays (the engine holds the box to half a texel up to one and a half)
        // (2: the radius of the engine's medium quality)
        sun.ShadowBlur = (f.Half > 0 ? f.Half : SunShadowBox.FilterHalf / (2f * SunShadowBox.ClientHalf / f.Atlas)) / 2f;
        sun.ShadowCasterMask = f.Casters ? uint.MaxValue : 0;
        if (f.Level >= 2)
            foreach (var n in Of<List<MultiMeshInstance3D>>(field, "staticShadowNodes"))
                if (IsInstanceValid(n)) n.Visible = f.Least <= 0 || LongestSide(n) >= f.Least;
    }

    static float LongestSide(MultiMeshInstance3D n)
    {
        if (n.Multimesh is not { InstanceCount: > 0 } mm) return 0;
        var box = mm.GetInstanceTransform(0) * mm.Mesh.GetAabb();
        return Math.Max(box.Size.X, Math.Max(box.Size.Y, box.Size.Z));
    }

    IEnumerable<Func<bool>> ShadowForms()
    {
        var only = Env("MS2_BA_SHADOW_FORMS").Split(',', StringSplitOptions.RemoveEmptyEntries);
        var forms = AllForms.Where(f => only.Length == 0 || only.Contains(f.Name)).ToArray();
        var places = Env("MS2_BA_SHADOW_AT", "queenstown,tria,fight").Split(',');
        int rounds = int.Parse(Env("MS2_BA_SHADOW_ROUNDS", "4"), CultureInfo.InvariantCulture);
        double seconds = double.Parse(Env("MS2_BA_SHADOW_S", "3"), CultureInfo.InvariantCulture);
        foreach (var (place, map) in new[] { ("queenstown", 2000064), ("tria", 2000001), ("fight", 2000290) })
        {
            if (!places.Contains(place)) continue;
            foreach (var w in Go(map, "to_" + place)) yield return w;
            Hold();
            if (place == "fight")
            {
                MakeNpcs(); MakeCrowd();
                yield return For(1);
                PutNpcs(new[] { (24000401, 12), (24000402, 10), (24000403, 10), (24000404, 10) }.SelectMany(m => Enumerable.Repeat(m.Item1, m.Item2)).ToList(), 200, 300);
                Appear(10);
                Effects(8);
            }
            yield return For(5);
            var field = CurrentField();
            var nodes = Of<List<MultiMeshInstance3D>>(field, "staticShadowNodes").Where(IsInstanceValid).ToList();
            Say($"shadow {place} square {field.SunBoxOn} blur {Of<DirectionalLight3D>(field, "sunLight").ShadowBlur} cells {nodes.Count} copies {nodes.Sum(n => n.Multimesh?.InstanceCount ?? 0)} option {GameOptions.Current.GraphicOption.ShadowLevel}");
            // how much of what may cast is how large
            foreach (var g in nodes.GroupBy(n => LongestSide(n) switch { < 50 => 50, < 100 => 100, < 151 => 151, < 200 => 200, < 400 => 400, < 800 => 800, _ => 9999 }).OrderBy(g => g.Key))
                Say($"shadow_size {place} under {g.Key} cells {g.Count()} copies {g.Sum(n => n.Multimesh.InstanceCount)} triangles {g.Sum(n => (long)n.Multimesh.InstanceCount * n.Multimesh.Mesh.GetFaces().Length / 3)}");
            for (int round = 1; round <= rounds; round++)
                foreach (var f in (round & 1) == 1 ? forms : forms.Reverse())
                {
                    UseForm(f);
                    yield return For(round == 1 ? 1.5 : 0.7);
                    string name = $"{place}.{f.Name}.{round}";
                    if (round == 1) { Shot($"{place}-{f.Name}"); yield return For(0.5); }
                    BeginPasses(); yield return For(seconds); End(name); SayPasses(name);
                    if (round == 1) SayDraws(name);
                }
            UseForm(forms[0]);
            if (place == "fight") { pendingFx = null; Vanish(); TakeNpcs(); yield return For(1); remotes.QueueFree(); remotes = null; npcs = null; }
        }
    }
}
