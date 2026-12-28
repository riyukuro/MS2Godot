using NUnit.Framework;
using Ms2.Formats.Options;

namespace Ms2.Formats.Tests;

[TestFixture]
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
    [TestCase("resource/model/effect", "common/warning_circle.dds", false)]
    public void FacesAndEffectsStayFull(string archive, string entry, bool halved) =>
        Assert.That(TextureDetailOptions.Halves(archive, entry), Is.EqualTo(halved));
}
