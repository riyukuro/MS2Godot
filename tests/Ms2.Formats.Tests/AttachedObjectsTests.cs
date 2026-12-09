using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Formats.Tests;

/// <summary>
/// A field entity's AttachedObjects (<see cref="FieldEntity.AttachedObjects"/>): "attach point;nif urn;translation;rotation;
/// scale" per key, which SceneGraphService::AttachSceneGraph places under the entity's scene root with the rotation built as
/// the entity's own. The Golden Tower plates' red ring (GitHub issue #95) is one: Eff_Quest_Target_Area 125 above each plate.
/// </summary>
[DataFixture]
public class AttachedObjectsTests
{
    static FieldEntity Entity(params (string index, string value)[] sets)
    {
        var raw = new XEntity { ModelName = "MS2TriggerMesh" };
        if (sets.Length > 0) raw.Sets["AttachedObjects"] = sets.ToList();
        return new FieldEntity { Raw = raw, Flat = new FlatModel { Name = "MS2TriggerMesh" } };
    }

    [Test]
    public void ParsesEveryKeyWithItsTransform()
    {
        Assert.That(Entity().AttachedObjects(), Is.Empty);
        var list = Entity(("Key00", ";urn:llid:fcd68e72-0000-0000-0000-000000000000;-30, -30, -70;0, 0, 90;1.35"),
                          ("Key01", "Scene Root;urn:llid:32821c97-0000-0000-0000-000000000000;0, -75, 0;0, 0, 0;2"),
                          ("Key02", ";;0, 0, 0;0, 0, 0;1")).AttachedObjects();
        Assert.That(list, Has.Count.EqualTo(2), "an entry without a nif attaches nothing");
        Assert.That(list[0].Key, Is.EqualTo("Key00"));
        Assert.That(list[0].AttachPoint, Is.Empty);
        Assert.That(list[0].Llid, Is.EqualTo("urn:llid:fcd68e72-0000-0000-0000-000000000000"));
        Assert.That(list[0].Local.S, Is.EqualTo(1.35).Within(1e-9));
        Assert.That(list[0].Local.T, Is.EqualTo(new Vec3(-30, -30, -70)));
        // 90 degrees about z, counter-clockwise as the entity's Rotation: x goes to y (scaled by 1.35)
        var x = list[0].Local.Compose(new Xform(new Vec3(1, 0, 0), Xform.Identity.R, 1)).T - list[0].Local.T;
        Assert.That(x.X, Is.EqualTo(0).Within(1e-9));
        Assert.That(x.Y, Is.EqualTo(1.35).Within(1e-9));
        Assert.That(list[1].AttachPoint, Is.EqualTo("Scene Root"));
        Assert.That(list[1].Local.T, Is.EqualTo(new Vec3(0, -75, 0)));
    }

    [Test] [GameData("kms")] public void KmsEveryAttachedNifIsAnEffectOnTheRoot() => Census("MS2_DATA");
    [Test] [GameData("gms2")] public void Gms2EveryAttachedNifIsAnEffectOnTheRoot() => Census("MS2_GMS2_DATA");

    /// <summary>
    /// Every field's AttachedObjects: each nif resolves to a model of the effect archive and hangs on the scene root (an
    /// empty point or "Scene Root"), which is what the field's draw (FieldBuilder.AttachedEffects) places; the Golden Tower
    /// 7F plates 301-308 carry the target ring.
    /// </summary>
    static void Census(string variable)
    {
        string data = DataSets.Dir();
        using var packs = new PackSet(data);
        var flats = new FlatLibrary(packs);
        var assets = new AssetIndex(packs);
        int fields = 0, entries = 0, effects = 0;
        var maps = new SortedSet<string>();
        var bad = new List<string>();
        var plates = new List<int>();
        var carriers = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (var x in packs.List(XBlock.Archive))
        {
            if (!x.StartsWith("xblock/", StringComparison.OrdinalIgnoreCase) || !x.EndsWith(".xblock", StringComparison.OrdinalIgnoreCase)) continue;
            string name = Path.GetFileNameWithoutExtension(x);
            var map = FieldMap.Load(packs, flats, name);
            fields++;
            foreach (var e in map.Entities)
            {
                foreach (var a in e.AttachedObjects())
                {
                    entries++;
                    maps.Add(name);
                    string carrier = $"{e.Flat?.Name}{(e.HasMixin("MS2Liftable") ? " lift" : "")}{(string.IsNullOrEmpty(e.Get("NifAsset")) ? " no-nif" : "")}{(e.Bool("IsVisible", true) ? "" : " hidden")}";
                    carriers[carrier] = carriers.GetValueOrDefault(carrier) + 1;
                    var (archive, entry) = assets.Resolve(a.Llid);
                    bool root = a.AttachPoint.Length == 0 || a.AttachPoint == "Scene Root";
                    if (archive == null || !string.Equals(archive, FieldEntity.EffectArchive, StringComparison.OrdinalIgnoreCase) || !root)
                        bad.Add($"{name} {e.Name} {a.Key}: '{a.AttachPoint}' {a.Llid} -> {archive}/{entry}");
                    else effects++;
                    if (name.Equals("02000241_bf", StringComparison.OrdinalIgnoreCase) && entry == "ugc_test/eff_quest_target_area.nif"
                        && a.Local.T == new Vec3(0, 0, 125))
                        plates.Add((int)e.Number("TriggerObjectID"));
                }
            }
        }
        TestContext.Progress.WriteLine($"{variable}: {fields} fields, {entries} attached nifs on {maps.Count} maps, {effects} effect models on the root; " +
                                       $"Golden Tower 7F plates {string.Join(",", plates.OrderBy(i => i))}; carriers {string.Join(", ", carriers.Select(c => $"{c.Key} x{c.Value}"))}");
        Assert.That(bad, Is.Empty);
        Assert.That(entries, Is.GreaterThan(0));
        Assert.That(plates.OrderBy(i => i), Is.EqualTo(Enumerable.Range(301, 8)));
    }
}
