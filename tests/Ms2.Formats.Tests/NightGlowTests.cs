using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ms2.Formats.Model;
using Ms2.Formats.Nif;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The lamp parts that glow at night under the day and night cycle (<see cref="NightGlow"/>).</summary>
[DataFixture]
public class NightGlowTests
{
    const int Mix = 1 | 6 << 1 | 7 << 5, Add = 1 | 6 << 1;

    static ModelMesh Mesh(int alpha = -1, string material = null, float[] emissive = null, bool glow = false)
    {
        var m = new ModelMesh { AlphaFlags = alpha, Material = material, Emissive = emissive };
        if (glow) m.Textures["glow"] = "glow.dds";
        return m;
    }

    static NightGlowForm[] Forms(string entry, params ModelMesh[] meshes) => NightGlow.Forms(NightGlow.Archive, entry, meshes);

    [Test]
    public void LampModelsByName()
    {
        foreach (var e in new[] { "kerningcity/field/ke_fi_prop_light_a01.nif", "ca_fi_prop_lamp_a01.nif", "ks_fi_prop_drilllight_a01.nif",
                     "co_fi_prop_whitelight_c01.nif", "eff_co_streetlight_a01.nif", "ks_fi_prop_walllamp_a01.nif", "xx_fi_prop_lantern_a01.nif",
                     "light_a01.nif" })
            Assert.That(NightGlow.LampModel(NightGlow.Archive, e), Is.True, e);
        foreach (var e in new[] { "xx_fi_prop_spotlight_a01.nif", "xx_fi_sunlight_a01.nif", "xx_fi_prop_lighthouse_a01.nif",
                     "xx_fi_prop_torch_a01.nif", "ry_floor_window_a01.nif" })
            Assert.That(NightGlow.LampModel(NightGlow.Archive, e), Is.False, e);
        Assert.That(NightGlow.LampModel("Resource/Model/Item", "ca_fi_prop_lamp_a01.nif"), Is.False);
    }

    [Test]
    public void HeadGlowsWholeAndTheBodyStaysDark()
    {
        // the glass material, or an alpha-blended mesh with its own emissive
        Assert.That(Forms("ke_fi_prop_light_a01.nif", Mesh(), Mesh(Mix, "MS2GlassMaterial", new[] { 0.2f, 0.2f, 0.2f })),
            Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.Whole }));
        Assert.That(Forms("ke_fi_prop_light_a01.nif", Mesh(), Mesh(Mix, null, new[] { 0.5f, 0.4f, 0f })),
            Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.Whole }));
        // a glow-mapped glass head lights itself already, and an alpha-blended part without emissive is no head
        Assert.That(Forms("ke_fi_prop_light_a01.nif", Mesh(), Mesh(Mix, "MS2GlassMaterial", glow: true)),
            Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.None }));
        Assert.That(Forms("ke_fi_prop_light_a01.nif", Mesh(), Mesh(Mix, null, new[] { 0f, 0f, 0f })),
            Is.EqualTo(new[] { NightGlowForm.Bright, NightGlowForm.None }));
    }

    [Test]
    public void SelfLitLampsStayAsTheyAre()
    {
        Assert.That(Forms("ca_fi_prop_lamp_a02.nif", Mesh(), Mesh(Add)), Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.None }));
        Assert.That(Forms("ca_fi_prop_lamp_a02.nif", Mesh(), Mesh(glow: true)), Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.None }));
    }

    [Test]
    public void BodyOnlyLampGlowsOnItsBrightTexels()
    {
        Assert.That(Forms("fa_fi_prop_light_a01.nif", Mesh(), Mesh()), Is.EqualTo(new[] { NightGlowForm.Bright, NightGlowForm.Bright }));
        Assert.That(Forms("xx_fi_prop_tree_a01.nif", Mesh(), Mesh(Mix, "MS2GlassMaterial", new[] { 1f, 1f, 1f })),
            Is.EqualTo(new[] { NightGlowForm.None, NightGlowForm.None }));
        var (k, lo, hi) = NightGlow.Param(NightGlowForm.Bright);
        Assert.That(k, Is.GreaterThan(0f));
        Assert.That(lo, Is.GreaterThanOrEqualTo(0f).And.LessThan(hi));
        Assert.That(NightGlow.Param(NightGlowForm.Whole).Low, Is.LessThan(0f));
        Assert.That(NightGlow.Param(NightGlowForm.None).Strength, Is.EqualTo(0f));
    }

    /// <summary>Every lamp model the cycle fields place, through the rule: the Kerning street lamp's globe and the Tria
    /// lantern glow, and the counts (models and placed instances per form) are logged for the report.</summary>
    [Test]
    [GameData]
    public void CycleFieldLamps()
    {
        var (packs, spec) = NifEnv.Open();
        var flats = new FlatLibrary(packs);
        var idx = AssetIndex.For(packs);
        var placed = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var x in FieldData.Document(packs).Root!.Elements("fieldData"))
        {
            var fd = FieldData.FromEntry(x);
            if (fd?.XBlock == null) continue;
            string bg;
            try { bg = (string)MapXBlock.Load(packs, fd.XBlock)?.Root?.Element("clientProperty")?.Attribute("bgDay"); }
            catch (Exception) { continue; }
            if (!DayNightFields.Applies(fd, bg)) continue;
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, fd.XBlock); }
            catch (Exception) { continue; }
            foreach (var e in map.Entities)
            {
                var llid = e.Get("NifAsset");
                if (llid == null || !llid.StartsWith("urn:llid:", StringComparison.Ordinal)) continue;
                var (a, en) = idx.Resolve(llid);
                if (!NightGlow.LampModel(a, en)) continue;
                placed[en] = placed.GetValueOrDefault(en) + 1;
            }
        }
        var models = new Dictionary<string, NightGlowForm>();   // per lamp model: Whole if it has a head, else Bright or None
        var forms = new Dictionary<string, NightGlowForm[]>();
        foreach (var en in placed.Keys)
        {
            ModelData md;
            try { md = ModelData.Load(NifFile.Load(spec, packs.Read(NightGlow.Archive, en))); }
            catch (Exception) { continue; }
            var f = NightGlow.Forms(NightGlow.Archive, en, md.Meshes);
            forms[en] = f;
            models[en] = f.Contains(NightGlowForm.Whole) ? NightGlowForm.Whole : f.Contains(NightGlowForm.Bright) ? NightGlowForm.Bright : NightGlowForm.None;
        }
        string Count(NightGlowForm f) => $"{models.Count(m => m.Value == f)} models, {models.Where(m => m.Value == f).Sum(m => placed[m.Key])} placed";
        TestContext.Progress.WriteLine($"{DataSets.Var}: {models.Count} lamp models in the cycle fields; head {Count(NightGlowForm.Whole)}; "
            + $"painted {Count(NightGlowForm.Bright)}; self-lit {Count(NightGlowForm.None)}; painted: "
            + string.Join(", ", models.Where(m => m.Value == NightGlowForm.Bright).OrderByDescending(m => placed[m.Key]).Select(m => $"{Path.GetFileNameWithoutExtension(m.Key)} {placed[m.Key]}")));

        string kerning = forms.Keys.Single(k => Path.GetFileName(k).Equals("ke_fi_prop_light_a01.nif", StringComparison.OrdinalIgnoreCase));
        Assert.That(forms[kerning].Count(f => f == NightGlowForm.Whole), Is.EqualTo(1));
        Assert.That(forms[kerning].Count(f => f == NightGlowForm.Bright), Is.Zero);
        string tria = forms.Keys.Single(k => Path.GetFileName(k).Equals("fa_fi_prop_light_a01.nif", StringComparison.OrdinalIgnoreCase));
        Assert.That(forms[tria], Has.Some.EqualTo(NightGlowForm.Bright));
        Assert.That(models.Count(m => m.Value == NightGlowForm.Bright), Is.GreaterThan(5));
        Assert.That(models.Count(m => m.Value == NightGlowForm.None), Is.GreaterThan(models.Count / 2));   // most lamps light themselves
    }
}
