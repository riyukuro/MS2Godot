using System.Globalization;
using System.Xml.Linq;
using Ms2.Audio;
using Ms2.Formats.Pack;
using NUnit.Framework;

namespace Ms2.Audio.Tests;

/// <summary>
/// table/pitchSound.xml as SoundPropertyMgr::LoadPitchSound (soundproperty.cpp:565) stores it and CSoundEventEffect::vfunc_3
/// (soundeventmgr.cpp:483-487) looks it up through FindPitch (:724) for a voice group's sound.
/// </summary>
[NonParallelizable]
[DataFixture]
public class PitchSoundTableTests
{
    const string Xml = """
        <ms2>
          <note id="1" pitch="9" pitchUnit="1"/>
          <pitchSound id="10" pitch="-1.5" pitchUnit="2"/>
          <other id=" 11x" pitch=" +.5e1x" pitchUnit="3"/>
          <pitchSound id="12" pitch="abc"/>
          <pitchSound id="10" pitch="1" pitchUnit="1"/>
          <pitchSound pitch="2" pitchUnit="2"/>
        </ms2>
        """;

    [Test]
    public void TheRowsAreReadAsLoadPitchSoundReadsThem()
    {
        var t = PitchSoundTable.Parse(Xml);
        Assert.That(t.Find(1, out _), Is.False, "an element before the first pitchSound is skipped");
        Assert.That(t.Find(10, out var a), Is.True);
        Assert.That(a, Is.EqualTo(new PitchSoundTable.Pitch(1f, 1)), "a later row of an id replaces an earlier one");
        Assert.That(t.Find(11, out var b), Is.True, "every element after the first pitchSound counts, whatever its name");
        Assert.That(b, Is.EqualTo(new PitchSoundTable.Pitch(5f, 3)), "sscanf reads the leading number");
        Assert.That(t.Find(12, out var c), Is.True);
        Assert.That(c, Is.EqualTo(new PitchSoundTable.Pitch(0f, 0)), "no number keeps 0 and RAW");
        Assert.That(t.Find(0, out var z), Is.True, "no id is id 0");
        Assert.That(z, Is.EqualTo(new PitchSoundTable.Pitch(2f, 2)));
        Assert.That(t.Count, Is.EqualTo(4));
        Assert.That(PitchSoundTable.Parse("<root><pitchSound id=\"1\"/></root>").Count, Is.Zero, "the root must be ms2");
    }

    [Test]
    public void OnlyAVoiceGroupWithAnObjectCodeLooksTheRowUp()
    {
        var t = PitchSoundTable.Parse(Xml);
        Assert.That(t.ForVoice(10, "ms2sound/sound/voice/male"), Is.EqualTo(new PitchSoundTable.Pitch(1f, 1)));
        Assert.That(t.ForVoice(10, "x/ms2sound/sound/voice"), Is.EqualTo(new PitchSoundTable.Pitch(1f, 1)), "CString::Find: anywhere in the group");
        Assert.That(t.ForVoice(10, "MS2Sound/Sound/Voice/ko/Normal/Male"), Is.EqualTo(new PitchSoundTable.Pitch(1f, 1)),
            "an effect xml's group as written: the effect param lowers it first (soundeventmgr.cpp:283-289)");
        Assert.That(t.ForVoice(0, "ms2sound/sound/voice/male"), Is.EqualTo(default(PitchSoundTable.Pitch)), "object code 0 asks nothing");
        Assert.That(t.ForVoice(10, "ms2sound/sound/item"), Is.EqualTo(default(PitchSoundTable.Pitch)), "another group asks nothing");
        Assert.That(t.ForVoice(10, null), Is.EqualTo(default(PitchSoundTable.Pitch)));
        Assert.That(t.ForVoice(99, "ms2sound/sound/voice/male"), Is.EqualTo(default(PitchSoundTable.Pitch)), "no row: the default record");
    }

    [TestCase(0, 5f, 1f)]
    [TestCase(1, 1f, 2f)]
    [TestCase(1, -1f, 0.5f)]
    [TestCase(2, 12f, 2f)]
    [TestCase(2, -12f, 0.5f)]
    [TestCase(3, 6f, 2f)]
    [TestCase(4, 6f, 1f)]
    public void TheUnitsGiveTheRateFactor(int units, float value, float factor) =>
        Assert.That(PitchSoundTable.Factor(new PitchSoundTable.Pitch(value, units)), Is.EqualTo(factor).Within(1e-5f));

    /// <summary>Every row of the data's table against its raw XML.</summary>
    [Test, GameData]
    public void EveryRowIsStoredWithItsOwnPitchAndUnits()
    {
        using var packs = new PackSet(DataSets.Dir());
        var text = System.Text.Encoding.UTF8.GetString(packs.Read("Xml", "table/pitchsound.xml"));
        var t = PitchSoundTable.Parse(text);
        var last = new Dictionary<int, (string Pitch, string Unit)>();
        foreach (var e in XDocument.Parse(text.TrimStart('﻿')).Root.Elements("pitchSound"))
            last[int.Parse((string)e.Attribute("id"), CultureInfo.InvariantCulture)] = ((string)e.Attribute("pitch"), (string)e.Attribute("pitchUnit"));
        TestContext.Out.WriteLine($"pitchSound rows {last.Count}, kept {t.Count}");
        foreach (var (id, row) in last.OrderBy(kv => kv.Key))
            TestContext.Out.WriteLine($"  id {id} pitch {row.Pitch} unit {row.Unit}");
        Assert.That(t.Count, Is.EqualTo(last.Count));
        foreach (var (id, row) in last)
        {
            Assert.That(t.Find(id, out var p), Is.True, $"id {id}");
            var want = new PitchSoundTable.Pitch(row.Pitch == null ? 0f : float.Parse(row.Pitch, CultureInfo.InvariantCulture),
                row.Unit == null ? 0 : int.Parse(row.Unit, CultureInfo.InvariantCulture));
            Assert.That(p, Is.EqualTo(want), $"id {id}");
        }
    }
}
