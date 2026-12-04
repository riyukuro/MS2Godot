using System.Numerics;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>CBossTargetCamera (camera mode 0x12): the target point FUN_140a38570, the placed eye of vfunc_8 and the loose of
/// vfunc_39, on the values of Zakum's camera/map/02000207.xml.</summary>
public class BossTargetCameraTests
{
    static BossTargetCameraMode Zakum() => new(new BossTargetCameraData
    {
        HAngleDeg = 180f, VAngleDeg = 90f, DistanceOffset = 1500f, DetachDistance = 3000f, ViewOffsetZ = 375f,
        LerpSpeedMin = 0.01f, LerpSpeedMax = 0.01f, LerpDelayDistanceMin = 500f, LerpDelayDistanceMax = 3000f,
    });

    [Test]
    public void WithoutABossTheCameraLooksAtThePlayerFromZoomOut()
    {
        var m = Zakum();
        var t = m.TargetPoint(new Vector3(100, 200, 50), null);
        Assert.That(t, Is.EqualTo(new Vector3(100, 200, 425)));
        Assert.That(m.Distance, Is.EqualTo(2000f));
        var eye = m.Eye(t);                                  // h 180: behind on -y; v 90: level
        Assert.That(eye.X, Is.EqualTo(100f).Within(0.5f));
        Assert.That(eye.Y, Is.EqualTo(-1800f).Within(0.01f));
        Assert.That(eye.Z, Is.EqualTo(425f).Within(0.5f));
    }

    [Test]
    public void ANewBossModeWithoutFileDataStartsAtItsConstructorState()
    {
        // SetMode(0x12) after a local mode: the constructor's m_68 = pi, m_6c = 1.3089969, the default data, no boss
        var m = new BossTargetCameraMode();
        Assert.That(m.HAngle, Is.EqualTo(3.1415927f));
        Assert.That(m.VAngle, Is.EqualTo(1.3089969f));
        Assert.That(m.BossId, Is.EqualTo(0));
        Assert.That(m.Data.ViewOffsetZ, Is.EqualTo(200f));
        var t = m.TargetPoint(new Vector3(0, 0, 0), null);
        Assert.That(t, Is.EqualTo(new Vector3(0, 0, 200)));
        var eye = m.Eye(t);                                  // h pi: behind on -y; v 75 degrees: cos 0.2588 up
        Assert.That(eye.X, Is.EqualTo(0f).Within(0.5f));
        Assert.That(eye.Y, Is.EqualTo(-2000f).Within(0.01f));
        Assert.That(eye.Z, Is.EqualTo(200f + 2000f * 0.25881904f).Within(0.5f));
    }

    [Test]
    public void ABossInRangeMovesTheTargetToItHalfWayUp()
    {
        var m = Zakum();
        var t = m.TargetPoint(Vector3.Zero, new Vector3(1000, 0, 200));
        Assert.That(m.Distance, Is.EqualTo(MathF.Sqrt(1000f * 1000f + 200f * 200f) + 1500f).Within(0.01f));
        Assert.That(t, Is.EqualTo(new Vector3(1000, 0, 475)));
    }

    [Test]
    public void ABossPastDetachDistanceIsLeftOut()
    {
        var m = Zakum();
        var t = m.TargetPoint(Vector3.Zero, new Vector3(1600, 0, 0));      // 1600 + 1500 > 3000
        Assert.That(t, Is.EqualTo(new Vector3(0, 0, 375)));
        Assert.That(m.Distance, Is.EqualTo(2000f));
    }

    [TestCase(500f, 0.005f)]
    [TestCase(999f, 0.005f)]
    [TestCase(1000f, 0.005f)]
    [TestCase(1500f, 0.003f)]
    [TestCase(2000f, 0.001f)]
    [TestCase(2500f, 0.001f)]
    public void TheLooseBlendsFromMaxToMinOverTheDelayRange(float gap, float want)
    {
        var m = new BossTargetCameraMode(new BossTargetCameraData());
        Assert.That(m.LerpSpeed(gap), Is.EqualTo(want).Within(1e-6f));
    }
}

/// <summary>The field camera files: every field that sets useFileSetting, loaded as LoadMapCamera does.</summary>
[DataFixture]
public class BossTargetCameraDataTests
{
    [Test]
    [GameData]
    public void ZakumsFieldLoadsItsBossTargetCamera()
    {
        var packs = new PackSet(DataSets.Dir());
        var f = FieldData.FindById(packs, 2000207);
        Assert.That(f.Camera.UseFileSetting, Is.True);
        var d = BossTargetCameraData.Load(packs, f);
        Assert.That(d, Is.Not.Null);
        Assert.That(d.HAngleDeg, Is.EqualTo(180f));
        Assert.That(d.VAngleDeg, Is.EqualTo(90f));
        Assert.That(d.DistanceOffset, Is.EqualTo(1500f));
        Assert.That(d.DetachDistance, Is.EqualTo(3000f));
        Assert.That(d.ViewOffsetZ, Is.EqualTo(375f));
        Assert.That(d.LerpSpeedMin, Is.EqualTo(0.01f));
        Assert.That(d.LerpSpeedMax, Is.EqualTo(0.01f));
        Assert.That(d.LerpDelayDistanceMin, Is.EqualTo(500f));
        Assert.That(d.LerpDelayDistanceMax, Is.EqualTo(3000f));
        Assert.That(d.ZoomOut, Is.EqualTo(2000f));                // the file's "zoomout" is not the read "zoomOut"
        Assert.That(d.Distance, Is.EqualTo(f.Camera.Distance));   // not in the file: the field's camera
    }

    [Test]
    [GameData]
    public void OnlyZakumsFieldHasABossTargetCamera()
    {
        var packs = new PackSet(DataSets.Dir());
        var withFile = new SortedSet<int>();
        var boss = new SortedSet<int>();
        foreach (var fd in FieldData.Document(packs).Root.Elements("fieldData"))
        {
            var f = FieldData.FindById(packs, (int)fd.Attribute("id"));
            if (f == null || !f.Camera.UseFileSetting) continue;
            withFile.Add(f.Id);
            if (BossTargetCameraData.Load(packs, f) != null) boss.Add(f.Id);
        }
        TestContext.WriteLine($"{DataSets.Var}: useFileSetting {string.Join(", ", withFile)}; boss target {string.Join(", ", boss)}");
        Assert.That(boss, Is.EqualTo(new[] { 2000207 }));
    }
}
