using NUnit.Framework;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Formats.World;

namespace Ms2.Formats.Tests;

[DataFixture]
public class TextureDetailOptionsTests
{
    [TestCase(null, TextureDetailOptions.Full, true)]
    [TestCase("", TextureDetailOptions.Full, true)]
    [TestCase("Full", TextureDetailOptions.Full, true)]
    [TestCase(" REDUCED ", TextureDetailOptions.Reduced, true)]
    [TestCase("half", TextureDetailOptions.Full, false)]
    public void ReadsTheSettingsText(string text, int value, bool known)
    {
        Assert.That(TextureDetailOptions.Parse(text, out bool k), Is.EqualTo(value));
        Assert.That(k, Is.EqualTo(known));
    }

    [Test]
    public void WhatIsWrittenIsReadBack()
    {
        foreach (int v in TextureDetailOptions.Values) Assert.That(TextureDetailOptions.Parse(TextureDetailOptions.ConfigName(v), out _), Is.EqualTo(v));
        Assert.That(TextureDetailOptions.Labels, Has.Length.EqualTo(TextureDetailOptions.Values.Length));
    }

    [TestCase("Resource/Model/Textures", "ground/tw_grass_01.dds", true)]
    [TestCase("Resource/Model/Textures", "item_face/00300001_m_idle.dds", false)]
    [TestCase("Resource/Model/Textures", "npc/Girl_Face_idle01.dds", false)]
    [TestCase("Resource/Model/Textures", "npc_common/02020140_m_brownmushroom_idle01.dds", false)]
    [TestCase("Resource/Model/Textures", "npc_boss/23000065_b_tigerhugewildtoothbrown_damege.dds", false)]
    [TestCase("Resource/Model/Textures", "npc_friendly/11000001_girl_e01m02.dds", false)]
    [TestCase("Resource/Model/Textures", "npc_common/02020140_m_brownmushroom_n.dds", true)]
    [TestCase("Resource/Model/Textures", "npc_common/dead.txt/02020140_m_mushroom_d.dds", true)]
    [TestCase("Resource/Model/Textures", "ground/tw_trap_idle01.dds", true)]
    [TestCase("resource/model/effect", "common/warning_circle.dds", false)]
    public void FacesAndEffectsStayFull(string archive, string entry, bool halved) =>
        Assert.That(TextureDetailOptions.Halves(archive, entry), Is.EqualTo(halved));

    /// <summary>The pictures the emotion library puts on faces, monsters' among them, stay full. Left over: under 5 % whose name tells
    /// nothing of a face (a monster with one picture for all of it, "..._d.dds").</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheEmotionLibrarysPicturesStayFull(string variable)
    {
        using var packs = new PackSet(DataSets.Dir());
        var all = new HashSet<string>();
        foreach (var type in new[] { EmotionTable.Npc, EmotionTable.Item })
        {
            var table = new EmotionTable(packs, type);
            string folder = "emotion/" + type.ToLowerInvariant() + "/";
            foreach (var file in packs.List("Xml").Where(e => e.StartsWith(folder, StringComparison.OrdinalIgnoreCase)))
                if (uint.TryParse(Path.GetFileNameWithoutExtension(file), out uint id) && table.Group(id) is { } g)
                    foreach (var f in g.Names.Select(g.Find).Where(d => d?.Texture != null).SelectMany(d => d.Texture.Frames))
                        if (f.BaseEntry(g.ItemCode) is { Length: > 0 } e && packs.Exists(EmotionTextureFrame.Archive, e)) all.Add(e);
        }
        var halved = all.Where(e => TextureDetailOptions.Halves(EmotionTextureFrame.Archive, e)).OrderBy(e => e).ToList();
        TestContext.Out.WriteLine($"{all.Count} pictures, {halved.Count} halved: {string.Join(", ", halved.Take(400))}");
        Assert.That(all, Has.Count.GreaterThan(2000));
        Assert.That(halved.Count, Is.LessThan(all.Count / 20));
    }
}
