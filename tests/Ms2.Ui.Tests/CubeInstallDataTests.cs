using System.Numerics;
using Ms2.Net.Packets;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>
/// ItemInstallData (itemdatastruct.cpp:1290-1317) and where the client reads its cubeProp, animatable and staticAngle:
/// a placed cube answers GetCubeByEntity, FUN_1410b9080 and the ray pick only with its item's cubeProp (cube field70,
/// cubemapinformationservice_3.cpp:675-690, :721, :2694), and cube mode 1 rotates the placed cube by the construction guide's yaw
/// plus the item's staticAngle (cubecraft_2.cpp:981-985). animatable and indoor are parse-only (see <see cref="ItemData.InstallAnimatable"/>).
/// </summary>
[DataFixture]
public class CubeInstallDataTests
{
    static CubeCellMap MapOf(ItemData d)
    {
        var m = new CubeCellMap { ItemDataOf = id => id == d.Id ? d : null };
        Assert.That(m.Place(CubeCell.Key(2, 3, 1), new CubeItemInfo { ItemId = d.Id, InstanceId = 1, Count = 1 }, _ => true), Is.True);
        return m;
    }

    static readonly Vector3 InsideCell = new(2 * CubeCell.Size, 3 * CubeCell.Size, 1 * CubeCell.Size + CubeCell.Size / 2);

    [Test]
    public void APlacedCubeIsFoundByTheEntityAndNeighbourLookupsOnlyWithCubeProp()
    {
        var plain = MapOf(new ItemData { Id = 50100001 });
        Assert.That(plain.CubeAt(InsideCell), Is.Null);
        Assert.That(plain.Neighbour((2, 3, 0), 0, 0, 1), Is.Null);
        var prop = MapOf(new ItemData { Id = 50100001, InstallCubeProp = 1 });
        Assert.That(prop.CubeAt(InsideCell), Is.EqualTo((2, 3, 1)));
        Assert.That(prop.Neighbour((2, 3, 0), 0, 0, 1), Is.EqualTo((2, 3, 1)));
    }

    [Test]
    public void AMapCubeIsStillFoundWithoutAnItem()
    {
        var m = new CubeCellMap();
        m.AddMapCube((2, 3, 1), new Vector3(2 * CubeCell.Size, 3 * CubeCell.Size, CubeCell.Size));
        Assert.That(m.CubeAt(InsideCell), Is.EqualTo((2, 3, 1)));
    }

    [Test]
    public void TheNewAttributesAreRead()
    {
        var d = ItemData.Load(1, System.Xml.Linq.XElement.Parse("<e><install animatable=\"1\" indoor=\"1\" cubeProp=\"1\"/></e>"));
        Assert.That((d.InstallAnimatable, d.InstallIndoor, d.InstallCubeProp), Is.EqualTo((1, 1, 1)));
        Assert.That(ItemData.Load(1, System.Xml.Linq.XElement.Parse("<e><install/></e>")).InstallAnimatable, Is.EqualTo(0));
    }

    sealed class Cells : ICubeCells
    {
        public bool HasCubeAtKey(int key) => false;
        public bool TryCubeItemAtKey(int key, out CubeItemInfo item) { item = null; return false; }
    }

    sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal => true;
        public Vector3 Point => new(1000f, 2000f, 300f);
        public float RotZ => 0;
        public float TargetYaw => 0;
        public int StateId => 1;
        public ICubeCells Cubes { get; } = new Cells();
    }

    [Test, GameData]
    public void EveryItemsInstallFieldsAreKeptAndUsed()
    {
        var packs = TestData.Packs(DataSets.Dir());
        var tables = GameTables.Shared(packs, "en");
        int attachableSkipped = 0, yawChecked = 0, installs = 0, animatable = 0, indoor = 0, staticAngle = 0, cubeProp = 0;
        var bad = new List<string>();
        foreach (var (id, env) in ItemSweep.Environments(packs))
        {
            if (env.Element("install") is not { } inst) continue;
            var d = tables.Items.Get(id);
            if (d == null) { bad.Add($"{id}: no ItemData"); continue; }
            installs++;
            int Raw(string a) => int.TryParse((string)inst.Attribute(a), out int v) ? v : 0;
            float angle = float.TryParse((string)inst.Attribute("staticAngle"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f) ? f : 0;
            if (d.InstallAnimatable != Raw("animatable")) bad.Add($"{id}: animatable {d.InstallAnimatable} != {Raw("animatable")}");
            if (d.InstallIndoor != Raw("indoor")) bad.Add($"{id}: indoor {d.InstallIndoor} != {Raw("indoor")}");
            if (d.InstallCubeProp != Raw("cubeProp")) bad.Add($"{id}: cubeProp {d.InstallCubeProp} != {Raw("cubeProp")}");
            if (d.InstallStaticAngle != angle) bad.Add($"{id}: staticAngle {d.InstallStaticAngle} != {angle}");
            if (Raw("animatable") != 0) animatable++;
            if (Raw("indoor") != 0) indoor++;
            if (angle != 0) staticAngle++;
            if (Raw("cubeProp") != 0) cubeProp++;

            // the cell lookups: the placed cube answers only with cubeProp
            var map = MapOf(d);
            bool found = map.CubeAt(InsideCell) != null;
            if (found != (Raw("cubeProp") != 0)) bad.Add($"{id}: CubeAt {found} with cubeProp {Raw("cubeProp")}");

            // cube mode 1: the guide's yaw 0 plus the staticAngle, snapped, then normalized for a free cell
            if (angle != 0 && Raw("attachable") != 0) attachableSkipped++;   // the attach path (FUN_1410aded0) takes no yaw
            else if (angle != 0)
            {
                yawChecked++;
                var c = new CubeCraftState { Owner = new Owner() };
                c.NewPc(); c.ModelAttached();
                c.Set(1, 2, new CubeItemInfo { ItemId = id, InstanceId = 1, Count = 1 }, dead: false);
                c.CreateGuide(1, 5, new Vector3(1000f, 2000f, 300f), Vector3.Zero, id);
                var stop = c.ConfirmPlacement(false, i => i == id ? d : null, out var send);
                float snapped = angle < 0 ? (float)(int)((angle - 89f) / 90f) * 90f : (float)(int)((angle + 89f) / 90f) * 90f;
                float expect = (float)(((int)snapped % 360 + 360) % 360);
                if (stop != CubeCraftState.PlacementStop.Send || send is not Ms2.Net.Packets.CubePlaceRequest r || r.Yaw != expect)
                    bad.Add($"{id}: staticAngle {angle} stop {stop} yaw {(send as Ms2.Net.Packets.CubePlaceRequest)?.Yaw} != {expect}");
            }
        }
        TestContext.Out.WriteLine($"install items {installs}, animatable {animatable}, indoor {indoor}, staticAngle {staticAngle}, cubeProp {cubeProp}, yaw checked {yawChecked}, attachable (attach path) {attachableSkipped}");
        Assert.That(bad, Is.Empty, string.Join("\n", bad.Take(10)));
        Assert.That(installs, Is.GreaterThan(1000));
    }
}
