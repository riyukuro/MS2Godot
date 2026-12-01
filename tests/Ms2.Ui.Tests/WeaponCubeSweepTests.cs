using System.Numerics;
using Ms2.Formats.Model;
using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// Every object weapon cube of every map (an MS2CubeProp entity with IsObjectWeapon) on the data: the count, the active distance
/// (ObjectWeaponActiveDistance, 150 when the entity leaves it unset) and the pullable flag (IsVisible), read through
/// <see cref="CubeCellMap.MapTraits"/>, and what <see cref="PullObjectWeapon"/> and <see cref="MouseInteract.FindWeapon"/> make of
/// each: a visible cube in the cell near the pc and in range is picked by the key and by the mouse, a hidden one by neither.
/// </summary>
[DataFixture]
public class WeaponCubeSweepTests
{
    [Test]
    [GameData]
    public void EveryWeaponCubeOfEveryMapIsPickedByItsRangeAndItsFlag()
    {
        var packs = new PackSet(DataSets.Dir());
        var flats = new FlatLibrary(packs);
        int maps = 0, unreadable = 0, mapsWith = 0, weapons = 0, shadowed = 0, grouped = 0, hidden = 0, ranged = 0, picked = 0, outOfReach = 0;
        float minRange = float.MaxValue, maxRange = 0;
        foreach (var entry in packs.List(XBlock.Archive).Where(n => n.StartsWith("xblock/") && n.EndsWith(".xblock")).OrderBy(n => n, StringComparer.Ordinal))
        {
            string name = entry["xblock/".Length..^".xblock".Length];
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, name); } catch (Exception) { unreadable++; continue; }
            maps++;
            var cells = new CubeCellMap();
            var cubes = new List<(int Key, Vector3 At, CubeTraits Traits)>();
            foreach (var e in map.Entities)
            {
                if (!e.HasMixin("MS2CubeProp")) continue;
                var p = e.Position;
                var at = new Vector3((float)p.X, (float)p.Y, (float)p.Z);
                var t = CubeCellMap.MapTraits(e.Get);
                var cell = CubeCell.Of(at);
                // the map keeps the first cube of a cell (AddMapCube): a later weapon in a taken cell is not a cube of the map
                if (!cells.AddMapCube(cell, at, t))
                {
                    if (t.Weapon) shadowed++;
                    continue;
                }
                if (t.Weapon) cubes.Add((CubeCell.Key(cell.X, cell.Y, cell.Z), at, t));
            }
            if (cubes.Count == 0) continue;
            mapsWith++;
            Assert.That(cells.WeaponKeys, Is.EqualTo(cubes.Select(c => c.Key).ToList()), $"{name}: the weapon keys in the map's order");
            foreach (var (key, at, t) in cubes)
            {
                weapons++;
                if (t.Group != 0) grouped++;
                if (!t.Pullable) hidden++;
                if (t.ActiveDistance != CubeCell.WeaponDefaultDistance) ranged++;
                minRange = Math.Min(minRange, t.ActiveDistance);
                maxRange = Math.Max(maxRange, t.ActiveDistance);
                Assert.That(t.ActiveDistance, Is.GreaterThan(0f), $"{name} cube {key:x}: an active distance");
                bool pullable = t.Pullable && t.Group == 0;
                Assert.That(cells.TryPullableWeapon(key, out var pos, out var range), Is.EqualTo(pullable), $"{name} cube {key:x}");
                Assert.That(cells.IsWeaponCube(key), Is.True, $"{name} cube {key:x}: a hold answer names it");

                // the mouse picks it by its sphere from outside, whatever the range; a hidden or grouped cube by no ray
                int hit = MouseInteract.FindWeapon(cells, new Vec3(at.X, at.Y - 5000, at.Z + 75), new Vec3(0, 1, 0), out _);
                if (pullable) Assert.That(hit, Is.Not.EqualTo(-1), $"{name} cube {key:x}: the mouse pick");
                else Assert.That(hit, Is.Not.EqualTo(key), $"{name} cube {key:x}: refused by the mouse pick");

                // the key from the cell the pc's near cell is (a pc 75 short of the cube in x and y): picked when it is in
                // range, never when the cube is hidden; a cube at a negative x or y lies in the cell the client's own cell
                // search (which goes one cell down there) does not name, so only the others are stood at
                if (at.X < 0 || at.Y < 0) { outOfReach++; continue; }
                var alone = new CubeCellMap();
                alone.AddMapCube(CubeCell.Of(at), at, t);
                var from = new Vector3(at.X - 75f, at.Y - 75f, at.Z);
                if (from.X < 0 || from.Y < 0) { outOfReach++; continue; }
                int found = PullObjectWeapon.Find(false, 1, from, 0f, alone);
                bool inRange = Vector3.Distance(at, from) <= range;
                if (pullable && inRange) { Assert.That(found, Is.EqualTo(key), $"{name} cube {key:x}: the key picks it"); picked++; }
                else Assert.That(found, Is.EqualTo(-1), $"{name} cube {key:x}: refused");
                Assert.That(PullObjectWeapon.Find(true, 1, from, 0f, alone), Is.EqualTo(-1), $"{name} cube {key:x}: refused while an item is held");
                if (pullable)
                {
                    // out of range: the pc a full range and more away along z, the cube's cell still the near one (the cell's
                    // z is the cube's, so the same pc position shifted up leaves it); no pick
                    var far = new Vector3(from.X, from.Y, from.Z + range + CubeCell.Size);
                    Assert.That(PullObjectWeapon.Find(false, 1, far, 0f, alone), Is.EqualTo(-1), $"{name} cube {key:x}: out of range");
                }
            }
        }
        TestContext.Out.WriteLine($"{DataSets.Name}: {maps} maps ({unreadable} unreadable), {mapsWith} with weapon cubes, {weapons} weapon cubes " +
            $"({hidden} hidden, {grouped} grouped, {ranged} with their own range {minRange}..{maxRange}, {shadowed} lost to an earlier cube of their cell), " +
            $"{picked} picked by the key, {outOfReach} not stood at");
        Assert.That(weapons, Is.GreaterThan(0), "the data has weapon cubes");
        // the counts the data holds today (a changed number is a data change to look at, not a failure of the pick)
        var (wantMaps, wantCubes) = DataSets.Name == "gms2" ? (282, 8472) : (287, 8507);
        Assert.That((mapsWith, weapons), Is.EqualTo((wantMaps, wantCubes)), "maps with weapon cubes, weapon cubes");
        Assert.That(maxRange, Is.EqualTo(900f), "the largest active distance");
        Assert.That(minRange, Is.EqualTo(75f), "the smallest active distance");
    }
}
