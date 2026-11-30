using Ms2.Formats.Pack;
using Ms2.Formats.World;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// The gull model (KfmAsset 2879cf7a) is placed by nine fields' own entity sets. The client moves a breakable actor every
/// update (CBreakableObject::Update, breakableobject.cpp:418-444), so each of those that has a move duration and distance
/// must hold a moving marker, and the game's actor node follows it (game/tests/breakable_actor_move.tscn). The watchtower
/// field's five are trigger actors with no move props: nothing moves them. Same set in the KMS and GMS2 data.
/// </summary>
[DataFixture]
public class GullActorCensusTests
{
    const string GullKfm = "2879cf7a-0000-0000-0000-000000000000";

    static readonly (string Field, int Moving, int Still)[] Fields =
    {
        ("02000062_tw_lith", 4, 0), ("02000063_bf", 2, 0), ("02000091_bf", 0, 5), ("02000139_bf", 2, 0),
        ("52000162_qd", 4, 0), ("63000001_cs", 3, 0), ("63000079_cs", 3, 0), ("63000089_cs", 3, 0), ("99999984_plantest_07", 4, 0),
    };

    static void Census(string variable)
    {
        using var packs = new PackSet(RcGap.Data(variable));
        var flats = new FlatLibrary(packs);
        int moving = 0, still = 0;
        foreach (var (field, wantMoving, wantStill) in Fields)
        {
            FieldMap map;
            try { map = FieldMap.Load(packs, flats, field); }
            catch (Exception ex) when (ex is FileNotFoundException or KeyNotFoundException or InvalidDataException)
            {
                Assert.Ignore($"{variable}: no field {field} ({ex.GetType().Name})");
                return;
            }
            var b = new BreakableObjects();
            b.AttachField(map.Entities);
            int m = 0, s = 0;
            foreach (var e in map.Entities)
            {
                if (e.Get("KfmAsset")?.Contains(GullKfm, StringComparison.OrdinalIgnoreCase) != true) continue;
                var marker = e.HasMixin("MS2Breakable") ? b.Find(e.Raw.Id) : null;
                if (marker is { Moves: true })
                {
                    m++;
                    // the leg is the distance over the duration, out and back (round type 2) with a turn at the far end
                    Assert.That(marker.Speed, Is.EqualTo((float)(e.Number("moveDistance") / marker.MoveTime)).Within(1e-3), $"{field} {e.Name}");
                    Assert.That(marker.Speed, Is.GreaterThan(100), $"{field} {e.Name}");
                }
                else s++;
            }
            Assert.That((m, s), Is.EqualTo((wantMoving, wantStill)), $"{variable} {field}: gull actors moving / still");
            moving += m; still += s;
        }
        TestContext.WriteLine($"{variable}: gull actors in {Fields.Length} fields: {moving} moving, {still} still");
    }

    [Test, GameData("kms")]
    public void EveryKmsGullActorWithAMovePathHoldsAMovingMarker() => Census("MS2_DATA");

    [Test, GameData("gms2")]
    public void EveryGms2GullActorWithAMovePathHoldsAMovingMarker() => Census("MS2_GMS2_DATA");
}
