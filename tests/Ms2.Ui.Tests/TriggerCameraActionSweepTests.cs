using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every camera trigger object (MS2TriggerCamera) of every field of MS2_DATA (KMS2_DEV) and MS2_GMS2_DATA (GMS2) against
/// TriggerObjectCamera::vfunc_3 (@0x140de7e00, triggeractioncli.cpp:858-953): an object whose XmlFilePath is not empty is
/// mode 5 and asks CActionCameraData::Get for that name (GetXmlPath("Camera", name), actioncameradata.cpp:74-96), which gives
/// null when the file is not in the data.
/// </summary>
[NonParallelizable]
[DataFixture]
public class TriggerCameraActionSweepTests
{
    [Test, GameData]
    public void EveryModeFiveCameraObjectsFileResolvesAsTheClientDoes()
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int fields = 0, cameras = 0, mode5 = 0, resolved = 0, missing = 0;
        var names = new SortedDictionary<string, int>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            fields++;
            foreach (var en in xb.Entities)
            {
                var e = new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) };
                if (!e.HasMixin("MS2TriggerCamera")) continue;
                cameras++;
                var path = e.Get("XmlFilePath");
                if (string.IsNullOrEmpty(path)) continue;
                mode5++;
                names[path] = names.GetValueOrDefault(path) + 1;
                var data = ActionCameraData.Get(packs, path);
                if (data == null) { missing++; continue; }
                resolved++;
                Assert.That(data.Path, Is.Not.Empty, $"{entry} {path}");
            }
        }
        TestContext.Progress.WriteLine($"{DataSets.Var}: {fields} fields, {cameras} camera objects, {mode5} with an XmlFilePath ({string.Join(" ", names.Select(k => k.Key + "=" + k.Value))}): {resolved} resolve, {missing} are not in the data (null, as the client's Get)");
        Assert.That(cameras, Is.GreaterThan(0));
        Assert.That(resolved + missing, Is.EqualTo(mode5));
    }

    /// <summary>The camera files the data holds: each one with an actionCamera node loads (Load, actioncameradata.cpp:74-96)
    /// with its camera model path, stayLocked and interpolationTime. The model is looked up in the camera model archive
    /// (triggeractioncli.cpp:918, "./Data/Resource/Model/Camera/" + path); the files that name one the archive lacks give no
    /// scene in the client (its Load returns null) and are counted, not failed.</summary>
    [Test, GameData]
    public void EveryActionCameraFileLoadsAndItsModelIsLookedUp()
    {
        using var packs = new PackSet(DataSets.Dir());
        int actions = 0, withModel = 0, withoutModel = 0;
        foreach (var entry in packs.List("Xml").Where(n => n.StartsWith("camera/") && n.EndsWith(".xml") && !n.StartsWith("camera/map/")))
        {
            var name = entry["camera/".Length..];
            if (!System.Text.Encoding.UTF8.GetString(packs.Read("Xml", entry)).Contains("<actionCamera")) continue;
            actions++;
            var d = ActionCameraData.Get(packs, name);
            Assert.That(d, Is.Not.Null, $"{entry} does not load");
            Assert.That(d.Path, Is.Not.Empty, entry);
            bool has = packs.Exists("Resource/Model/Camera", d.Path.ToLowerInvariant());
            if (has) withModel++; else withoutModel++;
            TestContext.Progress.WriteLine($"{DataSets.Var}: {entry} -> {d.Path} (model {(has ? "in" : "not in")} the archive) stayLocked {d.StayLocked} interpolation {d.InterpolationTime}");
        }
        Assert.That(actions, Is.GreaterThan(0));
        Assert.That(withModel + withoutModel, Is.EqualTo(actions));
    }

    /// <summary>The whole list of what sets the depth of field's range: each camera object's step start gives the post effect
    /// its DOFNear and DOFFar (TriggerObjectCamera::vfunc_3 :862-872 and FUN_140af0b70, Unk_CameraSetting defaults 250 and
    /// 18000), and the follow mode puts 250 / 18000 back (camera.cpp:2175-2186). Whether the effect draws at all is the
    /// graphic option advancedEffect alone (CDepthOfFieldManager::Initialize, depthoffieldmanager.cpp:56-79); no camera
    /// object or field row turns it on. Both sets: 60 objects in six fields have their own range (150/18000 x2, 250/1800 x32,
    /// 250/2800 x15, 2500/18000 x10, 350/18000 x1), the rest keep 250/18000.</summary>
    [Test]
    [DataCase("MS2_DATA", 60, "02000334_bf,51000003_dg,52000045_qd,52100101_qd,52100102_qd,52100108_qd")]
    [DataCase("MS2_GMS2_DATA", 60, "02000334_bf,51000003_dg,52000045_qd,52100101_qd,52100102_qd,52100108_qd")]
    [GameData]
    public void EveryCameraObjectsDepthOfFieldRange(string set, int otherRange, string otherFields)
    {
        using var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int cameras = 0;
        var ranges = new SortedDictionary<string, int>();
        var fields = new SortedSet<string>();
        foreach (var entry in packs.List(XBlock.Archive).Where(e => e.StartsWith("xblock/") && e.EndsWith(".xblock")))
        {
            XBlock xb;
            try { xb = XBlock.Parse(packs.Read(XBlock.Archive, entry)); } catch (Exception) { continue; }
            foreach (var en in xb.Entities)
            {
                var e = new FieldEntity { Raw = en, Flat = flats.Get(en.ModelName) };
                if (!e.HasMixin("MS2TriggerCamera")) continue;
                cameras++;
                double near = e.Number("DOFNear", 250), far = e.Number("DOFFar", 18000);
                var key = $"{near}/{far}";
                ranges[key] = ranges.GetValueOrDefault(key) + 1;
                if (near != 250 || far != 18000) fields.Add(entry["xblock/".Length..^".xblock".Length]);
            }
        }
        int other = ranges.Where(k => k.Key != "250/18000").Sum(k => k.Value);
        TestContext.Progress.WriteLine($"{set}: {cameras} camera objects; near/far {string.Join(" ", ranges.Select(k => k.Key + "=" + k.Value))}; other than 250/18000: {other} in {string.Join(",", fields)}");
        Assert.That(cameras, Is.GreaterThan(0));
        Assert.That(other, Is.EqualTo(otherRange));
        Assert.That(string.Join(",", fields), Is.EqualTo(otherFields));
    }

    [Test, GameData]
    public void ACameraFileAbsentFromTheDataIsNull()
    {
        using var packs = new PackSet(DataSets.Dir());
        Assert.That(ActionCameraData.Get(packs, "84000006_WD_Main.xml"), Is.Null);
        Assert.That(ActionCameraData.Get(packs, ""), Is.Null);
    }
}
