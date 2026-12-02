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

    [Test, GameData]
    public void ACameraFileAbsentFromTheDataIsNull()
    {
        using var packs = new PackSet(DataSets.Dir());
        Assert.That(ActionCameraData.Get(packs, "84000006_WD_Main.xml"), Is.Null);
        Assert.That(ActionCameraData.Get(packs, ""), Is.Null);
    }
}
