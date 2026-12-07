using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The textureoverride part (TextureOverrideEffectParam::vfunc_1 @0x14184b590, textureoverrideeffectparam.cpp:61-65)
/// and whether it makes an effect (<see cref="EffectTextureOverride"/>).</summary>
[DataFixture]
public class TextureOverrideTests
{
    static EffectPart Part(string effect) =>
        EffectTable.Parse(XDocument.Parse("<ms2><effects>" + effect + "</effects></ms2>"))[0];

    [Test]
    public void ThePartReadsItsTexturePath()
    {
        var p = Part("<effect type=\"textureoverride\" texturepath=\"Model/Effect/Textures/textureoverride_ice.dds\" loop=\"true\"/>");
        Assert.That(p.TypeId, Is.EqualTo(EffectSkipTable.TypeTextureOverride));
        Assert.That(p.OverrideTexture, Is.EqualTo("Model/Effect/Textures/textureoverride_ice.dds"));
        Assert.That(Part("<effect type=\"textureoverride\" TexturePath=\"x/y/z.dds\"/>").OverrideTexture, Is.Empty, "the name is read lower case only");
        Assert.That(Part("<effect type=\"chaoslight\" texturepath=\"x/y/z.dds\"/>").OverrideTexture, Is.Null, "other types do not read it");
    }

    [Test]
    public void APartThatNeitherLoopsNorLastsOrHasNoOwnerMakesNone()
    {
        var loop = Part("<effect type=\"textureoverride\" texturepath=\"a/b/c.dds\" loop=\"true\"/>");
        var lasts = Part("<effect type=\"textureoverride\" texturepath=\"a/b/c.dds\" duration=\"2\"/>");
        var none = Part("<effect type=\"textureoverride\" texturepath=\"a/b/c.dds\"/>");
        Assert.That(EffectTextureOverride.Makes(loop, true), Is.True);
        Assert.That(EffectTextureOverride.Makes(lasts, true), Is.True);
        Assert.That(EffectTextureOverride.Makes(none, true), Is.False, "CEffectParam::vfunc_2: loop false and duration 0");
        Assert.That(EffectTextureOverride.Makes(loop, false), Is.False, "vfunc_3: no owner");
        Assert.That(EffectTextureOverride.Makes(Part("<effect type=\"chaoslight\" loop=\"true\"/>"), true), Is.False);
        Assert.That(EffectRandom.ParamMade(new[] { none }, none), Is.False);
    }

    [Test]
    public void ThePathNamesTheArchiveByItsFirstTwoFolders()
    {
        Assert.That(EffectTextureOverride.Resolve("Model/Effect/Textures/textureoverride_ice.dds"),
            Is.EqualTo(("Resource/Model/Effect", "textures/textureoverride_ice.dds")));
        Assert.That(EffectTextureOverride.Resolve("Model\\Effect\\Textures\\A_B.DDS"), Is.EqualTo(("Resource/Model/Effect", "textures/a_b.dds")));
        Assert.That(EffectTextureOverride.Resolve("Model/x.dds"), Is.Null);
        Assert.That(EffectTextureOverride.Resolve(""), Is.Null);
    }

    /// <summary>Every textureoverride part in the effect xml (the freeze keep, the ice and fire lizard dragon and red bull
    /// armour defence ups, the ice house, the maid freeze, the shadow spirit ride, the ice background) loops and names a
    /// texture the effect archive has.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void EveryPartNamesATextureInThePacks(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var have = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        int parts = 0;
        var freeze = false;
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            List<EffectPart> list;
            try { list = EffectTable.Parse(PackXml.Parse(packs.Read("Xml", entry))); } catch { continue; }
            foreach (var p in list.Where(p => p.TypeId == EffectSkipTable.TypeTextureOverride))
            {
                parts++;
                Assert.That(EffectTextureOverride.Makes(p, true), Is.True, entry);
                var at = EffectTextureOverride.Resolve(p.OverrideTexture);
                Assert.That(at, Is.Not.Null, entry);
                if (!have.TryGetValue(at.Value.Archive, out var set))
                    have[at.Value.Archive] = set = new HashSet<string>(packs.List(at.Value.Archive).Select(e => e.ToLowerInvariant()), StringComparer.Ordinal);
                Assert.That(set, Does.Contain(at.Value.Entry), entry + " " + p.OverrideTexture);
                if (entry == "effect/additional/freeze/eff_additional_freeze_keep.xml")
                {
                    freeze = true;
                    Assert.That(p.OverrideTexture, Is.EqualTo("Model/Effect/Textures/textureoverride_ice.dds"));
                }
            }
        }
        TestContext.Out.WriteLine($"{env}: {parts} textureoverride parts");
        Assert.That(freeze, Is.True, "the freeze keep has one");
        Assert.That(parts, Is.GreaterThanOrEqualTo(8));
    }
}
