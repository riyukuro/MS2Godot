using System.Xml.Linq;
using Ms2.Formats.Pack;
using Ms2.Formats.Text;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>The cameraMove part (<see cref="EffectCameraMoveParam"/>, CCameraMoveEffectParam::vfunc_1 @0x140afe8f0) and its
/// owner test (vfunc_7 @0x140afeb90), worked by hand from the client's code.</summary>
[DataFixture]
public class CameraMoveParamTests
{
    static EffectPart Part(string effect) =>
        EffectTable.Parse(XDocument.Parse("<ms2><effects>" + effect + "</effects></ms2>"))[0];

    [Test]
    public void ThePartReadsItsPathTransformAttachAndUpdate()
    {
        var p = Part("<effect type=\"cameraMove\" filePath=\"A.nif\" duration=\"30\"><attachInfo attachToNode=\"TRUE\" applyNodeTransform=\"true\""
            + " parentNode=\"Scene Root\"/><transform translate=\"1, 2, 3\" rotation=\"0, 0, 90\"/></effect>");
        Assert.That(p.TypeId, Is.EqualTo(EffectSkipTable.TypeCameraMove));
        var c = p.CameraMove;
        Assert.That(c, Is.Not.Null);
        Assert.That((c.FilePath, c.ParentNode, c.AttachToNode, c.ApplyNodeTransform), Is.EqualTo(("A.nif", "Scene Root", true, true)));
        Assert.That(c.Translate, Is.EqualTo(new[] { 1f, 2f, 3f }));
        Assert.That(c.Rotation, Is.EqualTo(new[] { 0f, 0f, 90f }));
        Assert.That((c.UpdateTranslate, c.UpdateRotation), Is.EqualTo((true, true)), "attachToNode true sets both update bits");

        var d = Part("<effect type=\"cameraMove\"/>").CameraMove;
        Assert.That((d.FilePath, d.ParentNode, d.AttachToNode, d.ApplyNodeTransform, d.UpdateTranslate, d.UpdateRotation),
            Is.EqualTo(("", "", true, false, false, false)), "the constructor's values: attach true, but no update bits without the attribute");

        var e = Part("<effect type=\"cameraMove\"><attachInfo attachToNode=\"1\"/><update rotation=\"true\"/></effect>").CameraMove;
        Assert.That((e.AttachToNode, e.UpdateTranslate, e.UpdateRotation), Is.EqualTo((false, false, true)), "attachToNode is \"true\" by _stricmp only");
        var f = Part("<effect type=\"cameraMove\"><attachInfo attachToNode=\"true\"/><update translate=\"false\"/></effect>").CameraMove;
        Assert.That((f.UpdateTranslate, f.UpdateRotation), Is.EqualTo((false, true)), "update overrides the attach's bits");
        Assert.That(Part("<effect type=\"nif\" filePath=\"x.nif\"/>").CameraMove, Is.Null);
    }

    [Test]
    public void AnotherPcsEffectMakesNone()
    {
        var p = Part("<effect type=\"cameraMove\" filePath=\"A.nif\" duration=\"1\"/>");
        Assert.That(EffectCameraMoveParam.Makes(p, EffectOwner.OfKind(1)), Is.True);
        Assert.That(EffectCameraMoveParam.Makes(p, EffectOwner.OfKind(5)), Is.True);
        Assert.That(EffectCameraMoveParam.Makes(p, EffectOwner.OfKind(3)), Is.False, "vfunc_7: kind 3");
        var mine = Part("<effect type=\"cameraMove\" filePath=\"A.nif\" onlyCasterMyPC=\"true\"/>");
        Assert.That(EffectCameraMoveParam.Makes(mine, EffectOwner.OfKind(5)), Is.False, "CEffectParam::vfunc_7's filters");
        Assert.That(EffectCameraMoveParam.StartsPath(p, EffectOwner.OfKind(1), true), Is.True);
        Assert.That(EffectCameraMoveParam.StartsPath(p, EffectOwner.OfKind(1), false), Is.False, "no field camera");
        Assert.That(EffectCameraMoveParam.StartsPath(Part("<effect type=\"cameraMove\"/>"), EffectOwner.OfKind(1), true), Is.False, "no file path");
    }

    /// <summary>The only cameraMove part in the effect xml: the GM filming skill's cast.</summary>
    [GameData]
    [DataCase("MS2_DATA")]
    [DataCase("MS2_GMS2_DATA")]
    public void TheCastCameraPartReads(string env)
    {
        using var packs = new PackSet(DataSets.Dir());
        var found = new List<string>();
        foreach (var entry in packs.List("Xml").Where(e => e.StartsWith("effect/", StringComparison.Ordinal) && e.EndsWith(".xml", StringComparison.Ordinal)).OrderBy(e => e, StringComparer.Ordinal))
        {
            List<EffectPart> list;
            try { list = EffectTable.Parse(PackXml.Parse(packs.Read("Xml", entry))); } catch { continue; }
            foreach (var p in list.Where(p => p.TypeId == EffectSkipTable.TypeCameraMove))
            {
                found.Add(entry);
                Assert.That(p.CameraMove, Is.Not.Null, entry);
                if (entry == "effect/ch/common/eff_camera_cast_01.xml")
                    Assert.That((p.CameraMove.FilePath, p.CameraMove.ParentNode, p.CameraMove.AttachToNode, p.CameraMove.ApplyNodeTransform, p.Duration),
                        Is.EqualTo(("Eff_Beginner_Camera_Cast_Front.nif", "Scene Root", true, true, 30f)));
            }
        }
        TestContext.Out.WriteLine($"{env}: cameraMove parts in {string.Join(", ", found)}");
        Assert.That(found, Does.Contain("effect/ch/common/eff_camera_cast_01.xml"));
    }
}
