using System.Collections.Generic;
using System.Numerics;
using Ms2.Net.Packets;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>CConstructionGuideObject's create (CGuideObject::FUN_1410a1ee0, cubecraft_1.cpp:536-545) and remove
/// (CSceneStateGame::OnGuideObject mode 1, scenestategame.cpp:12312-12337) on the local pc, the cube mode 1 cell from the
/// guide (Unk_PCCubeCraft::FUN_1410a8af0 :355-359, Update :1557-1561) and the craft's SetMode / SetCurrentItem
/// (cubecraft_2.cpp:693-715, from ResponseCube modes 0 and 1).</summary>
public class ConstructionGuideTests
{
    sealed class Cells : ICubeCells
    {
        public readonly HashSet<int> Keys = new();
        public bool HasCubeAtKey(int key) => Keys.Contains(key);
    }

    sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal { get; set; } = true;
        public Vector3 Point { get; set; } = new(1000f, 1000f, 150f);
        public float RotZ { get; set; }
        public float TargetYaw { get; set; }
        public int StateId { get; set; } = 1;
        public Cells Cells = new();
        public ICubeCells Cubes => Cells;
    }

    static CubeCraftState Building(Owner o, int craftMode = 0)
    {
        var c = new CubeCraftState { Owner = o };
        c.NewPc();
        c.ModelAttached();
        c.Set(1, craftMode, new CubeItemInfo { ItemId = 50100001 }, dead: false);
        return c;
    }

    [Test]
    public void ACreatedGuideStartsAtTheOwnerPointRaisedFiftyAndKeepsThePacketDirection()
    {
        var c = Building(new Owner());
        var g = c.CreateGuide(guideId: 77, ownerUid: 5L, ownerPoint: new Vector3(300f, 450f, 150f),
            direction: new Vector3(0f, 0f, 90f), itemId: 50100001);
        Assert.That(c.Guide, Is.SameAs(g));
        Assert.That(g.Id, Is.EqualTo(77));
        Assert.That(g.Position, Is.EqualTo(new Vector3(300f, 450f, 200f)));
        Assert.That(g.Direction, Is.EqualTo(new Vector3(0f, 0f, 90f)));
        Assert.That(g.ItemId, Is.EqualTo(50100001));
    }

    /// <summary>Another player's guide (OnGuideObject type 0 for an owner that is not the local pc, scenestategame.cpp:12259-12351):
    /// it is that pc's guide 0, synced by its id and removed without ending any craft of the local pc.</summary>
    [Test]
    public void AnotherPlayersGuideIsCreatedSyncedAndRemovedOnItsOwnersState()
    {
        var remote = new CubeCraftState { Owner = new Owner { IsLocal = false } };
        remote.NewPc();
        var g = remote.CreateGuide(9, 42L, new Vector3(10f, 20f, 30f), new Vector3(0f, 0f, 45f), 50100001);
        Assert.That((remote.Guide, g.Position, g.OwnerUid), Is.EqualTo((g, new Vector3(10f, 20f, 80f), 42L)));
        Assert.That(remote.ApplyGuideSync(8, new[] { new StateSync { Position = new Vector3S(1, 2, 3) } }), Is.False, "another id");
        Assert.That(remote.ApplyGuideSync(9, new[] { new StateSync { Position = new Vector3S(100, 200, 300) } }), Is.True);
        Assert.That(g.Position, Is.EqualTo(new Vector3(100f, 200f, 300f)));
        Assert.That(remote.RemoveGuide(8, false, false), Is.EqualTo(CubeCraftState.GuideRemoval.None));
        Assert.That(remote.RemoveGuide(9, false, false), Is.EqualTo(CubeCraftState.GuideRemoval.Removed), "no craft of the local pc ends");
        Assert.That(remote.Guide, Is.Null);
    }

    /// <summary>CConstructionGuideObject::FUN_1410a2440 (cubecraft_1.cpp:587-642): the bird head's names are set and shown
    /// once per new craft item that has item data, an empty item hides it, an item without data leaves it, and outside cube
    /// mode 1 the guide's model goes so the next mode 1 frame shows the head again.</summary>
    [Test]
    public void TheGuideShowsTheBirdHeadOncePerNewItemWithDataAndHidesItForAnEmptyItem()
    {
        var c = Building(new Owner());
        var known = new HashSet<int> { 50100001, 50100002 };
        bool Exists(int id) => known.Contains(id);
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.None), "no guide");
        var g = c.CreateGuide(1, 5L, new Vector3(0f, 0f, 150f), Vector3.Zero, 50100001);
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.Show));
        Assert.That((g.Item.ItemId, g.HasModel), Is.EqualTo((50100001, true)));
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.None), "the same item: nothing again");
        c.SetCraftItem(new CubeItemInfo { ItemId = 50100002, InstanceId = 9 });
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.Show), "another item");
        c.SetCraftItem(new CubeItemInfo { ItemId = 50199999, InstanceId = 10 });
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.None), "no item data: FUN_1410a2a60 builds nothing");
        Assert.That((g.Item.ItemId, g.HasModel), Is.EqualTo((50199999, false)));
        c.SetCraftItem(null);
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.Hide), "an empty item hides the head");
        c.SetCraftItem(new CubeItemInfo { ItemId = 50100001, InstanceId = 11 });
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.Show));
        c.Set(2, 0, new CubeItemInfo { ItemId = 50100001, InstanceId = 11 }, dead: false);
        Assert.That((c.UpdateGuideItem(Exists), g.HasModel), Is.EqualTo((CubeCraftState.GuideHeadStep.None, false)), "out of mode 1: the model goes");
        c.Set(1, 0, new CubeItemInfo { ItemId = 50100001, InstanceId = 11 }, dead: false);
        Assert.That(c.UpdateGuideItem(Exists), Is.EqualTo(CubeCraftState.GuideHeadStep.Show), "back in mode 1: built and shown again");
    }

    [Test]
    public void TheCellOfCubeModeOneIsTheGuidePointMovedTwoHundredDown()
    {
        var c = Building(new Owner());
        c.CreateGuide(1, 5L, new Vector3(310f, 460f, 150f), Vector3.Zero, 1); // guide at z 200
        c.Update();
        // x, y: +75 then cell 150: (385,535) -> (300,450); z: 200-200 = 0 -> 0
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(300f, 450f, 0f)));
    }

    [Test]
    public void TheCellFollowsTheGuideAsItMoves()
    {
        var c = Building(new Owner());
        var g = c.CreateGuide(1, 5L, new Vector3(0f, 0f, 150f), Vector3.Zero, 1);
        c.Update();
        var first = c.Current.Cell;
        g.Position = new Vector3(400f, -100f, 600f);
        c.Update();
        // x 475 -> 450; y -100 + 75 = -25, a negative y goes one cell down: -175 truncates to cell -1 = -150; z 400 -> 300
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(450f, -150f, 300f)));
        Assert.That(c.Current.Cell, Is.Not.EqualTo(first));
    }

    [Test]
    public void TheGuideRotationDoesNotMoveTheCellAsTheDistanceAheadIsZero()
    {
        var c = Building(new Owner());
        c.CreateGuide(1, 5L, new Vector3(310f, 460f, 150f), new Vector3(0f, 0f, 135f), 1);
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(300f, 450f, 0f)));
    }

    [Test]
    public void AGuideThatExistsBeforeTheCraftGivesItsCellAtTheStart()
    {
        var o = new Owner();
        var c = new CubeCraftState { Owner = o };
        c.NewPc();
        c.ModelAttached();
        c.Set(1, 0, new CubeItemInfo { ItemId = 1 }, dead: false);
        c.CreateGuide(1, 5L, new Vector3(310f, 460f, 150f), Vector3.Zero, 1);
        c.Set(1, 0, new CubeItemInfo { ItemId = 1 }, dead: false); // a new craft starts with the guide in place
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(300f, 450f, 0f)));
    }

    [Test]
    public void WithoutAGuideTheCellOfCubeModeOneStaysWhereItWas()
    {
        var c = Building(new Owner());
        c.Update();
        Assert.That(c.Current.Cell, Is.EqualTo(Vector3.Zero));
    }

    [Test]
    public void CubeModeTwoStillTakesTheCellInFrontOfThePc()
    {
        var o = new Owner { Point = new Vector3(10f, 10f, 160f), RotZ = 90f };
        var c = new CubeCraftState { Owner = o };
        c.NewPc();
        c.ModelAttached();
        c.Set(2, 2, new CubeItemInfo { ItemId = 1 }, dead: false);
        c.CreateGuide(1, 5L, new Vector3(5000f, 5000f, 5000f), Vector3.Zero, 1);
        c.Update();
        // the held lift moves to the first free cell of its column, one down (FreeCell), the guide's point is not read
        Assert.That(c.Current.Cell, Is.EqualTo(new Vector3(150f, 0f, 0f)));
    }

    [Test]
    public void TheGuideSyncMovesTheGuideToTheRecordPoint()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        var recs = new List<StateSync> { new() { Position = new Vector3S(120, -40, 333) } };
        Assert.That(c.ApplyGuideSync(9, recs), Is.True);
        Assert.That(c.Guide.Position, Is.EqualTo(new Vector3(120f, -40f, 333f)));
    }

    [Test]
    public void ASyncOfAnotherGuideIsDropped()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        var recs = new List<StateSync> { new() { Position = new Vector3S(120, -40, 333) } };
        Assert.That(c.ApplyGuideSync(10, recs), Is.False);
        Assert.That(c.Guide.Position, Is.EqualTo(new Vector3(0f, 0f, 50f)));
    }

    [Test]
    public void TheRemoveOfTheGuideLeavesTheBuildModeOfTheLocalPcWithItsCraft()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        var r = c.RemoveGuide(9, ownerIsLocal: true, dead: false);
        Assert.That(c.Guide, Is.Null);
        Assert.That(r, Is.EqualTo(CubeCraftState.GuideRemoval.SendCraftModeOff));
        Assert.That(CubeCraftState.GuideEndedText, Is.EqualTo(0xbb2));
    }

    [Test]
    public void TheRemoveOfTheGuideOfAnotherPcSendsNothing()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        Assert.That(c.RemoveGuide(9, ownerIsLocal: false, dead: false), Is.EqualTo(CubeCraftState.GuideRemoval.Removed));
        Assert.That(c.Guide, Is.Null);
    }

    [Test]
    public void TheRemoveOfTheLocalGuideWithoutAnActiveCraftOnlyDropsTheGuide()
    {
        var c = new CubeCraftState { Owner = new Owner() };
        c.NewPc();
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        Assert.That(c.RemoveGuide(9, ownerIsLocal: true, dead: false), Is.EqualTo(CubeCraftState.GuideRemoval.Removed));
    }

    [Test]
    public void TheRemoveOfAnyGuideOfTheLocalPcEndsItsActiveCraft()
    {
        // OnGuideObject mode 1's end runs for every guide type (scenestategame.cpp:12334-12338): a skill magic guide's
        // remove, with no construction guide at all, still ends the local builder's craft
        var c = Building(new Owner());
        Assert.That(c.Guide, Is.Null);
        Assert.That(c.GuideRemovedEndsCraft(ownerIsLocal: true, dead: false), Is.True);
        Assert.That(c.GuideRemovedEndsCraft(ownerIsLocal: false, dead: false), Is.False);
        Assert.That(c.GuideRemovedEndsCraft(ownerIsLocal: true, dead: true), Is.False);
        var idle = new CubeCraftState { Owner = new Owner() };
        idle.NewPc();
        Assert.That(idle.GuideRemovedEndsCraft(ownerIsLocal: true, dead: false), Is.False);
    }

    [Test]
    public void TheRemoveOfAnUnknownGuideIsDropped()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        Assert.That(c.RemoveGuide(8, ownerIsLocal: true, dead: false), Is.EqualTo(CubeCraftState.GuideRemoval.None));
        Assert.That(c.Guide, Is.Not.Null);
    }

    [Test]
    public void ANewPcHasNoGuide()
    {
        var c = Building(new Owner());
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        c.NewPc();
        Assert.That(c.Guide, Is.Null);
    }

    [Test]
    public void ConfirmingInCubeModeOneNoLongerStopsAtTheMissingGuideOnceTheGuideIsThere()
    {
        var c = Building(new Owner());
        Assert.That(c.ConfirmPlacement(false, _ => null, out _), Is.EqualTo(CubeCraftState.PlacementStop.NoConstructionGuide));
        c.CreateGuide(9, 5L, Vector3.Zero, Vector3.Zero, 1);
        Assert.That(c.ConfirmPlacement(false, _ => null, out _), Is.Not.EqualTo(CubeCraftState.PlacementStop.NoConstructionGuide));
    }

    [Test]
    public void TheCraftModeAnswerSetsTheModeAndRebuildsTheCarriedModel()
    {
        var o = new Owner();
        var c = new CubeCraftState { Owner = o };
        c.NewPc();
        c.ModelAttached();
        c.Set(2, 1, new CubeItemInfo { ItemId = 7 }, dead: false);
        Assert.That(c.Current.CarriesItemModel, Is.False);
        int changed = 0;
        c.CraftChanged = () => changed++;
        c.SetCraftMode(0);
        Assert.That(c.Current.Mode, Is.EqualTo(0));
        Assert.That(c.Current.CarriesItemModel, Is.True);
        Assert.That(changed, Is.EqualTo(1));
    }

    [Test]
    public void TheCraftModeAnswerWithoutACraftDoesNothing()
    {
        var c = new CubeCraftState { Owner = new Owner() };
        c.NewPc();
        Assert.That(() => c.SetCraftMode(2), Throws.Nothing);
        Assert.That(c.Current, Is.Null);
    }

    [Test]
    public void TheCraftItemAnswerCopiesANewItemAndRebuilds()
    {
        var c = Building(new Owner(), craftMode: 0);
        bool? selected = null;
        c.CraftChanged = () => selected = true;
        var item = new CubeItemInfo { ItemId = 50100002, InstanceId = 44 };
        Assert.That(c.SetCraftItem(item), Is.True);
        Assert.That(c.Current.Item.ItemId, Is.EqualTo(50100002));
        Assert.That(c.Current.Item.InstanceId, Is.EqualTo(44));
        Assert.That(c.Current.Item, Is.Not.SameAs(item));
        Assert.That(selected, Is.True);
    }

    [Test]
    public void TheCraftItemAnswerOfTheSameInstanceAndItemChangesNothing()
    {
        var c = Building(new Owner(), craftMode: 0);
        var item = new CubeItemInfo { ItemId = 50100002, InstanceId = 44 };
        c.SetCraftItem(item);
        int changed = 0;
        c.CraftChanged = () => changed++;
        Assert.That(c.SetCraftItem(new CubeItemInfo { ItemId = 50100002, InstanceId = 44, Count = 9 }), Is.False);
        Assert.That(changed, Is.EqualTo(0));
    }

    [Test]
    public void ANullCraftItemClearsTheItem()
    {
        var c = Building(new Owner(), craftMode: 0);
        c.SetCraftItem(new CubeItemInfo { ItemId = 50100002, InstanceId = 44 });
        c.SetCraftItem(null);
        Assert.That(c.Current.Item.ItemId, Is.EqualTo(0));
    }
}
