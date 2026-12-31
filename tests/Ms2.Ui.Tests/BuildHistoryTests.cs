using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Formats.World;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary><see cref="BuildHistory"/> against a stand-in for the server that keeps the storage, the money and the held piece
/// and refuses, sells and answers in the server's order.</summary>
public class BuildHistoryTests
{
    const long Me = 77, Other = 88;
    const int Self = 5, Somebody = 6;
    const int Chair = 50100001, Table = 50100002, Note = 50100003, Maid = 50100004, Lamp = 50100005, Gate = 50100006;

    sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal => true;
        public Vector3 Point { get; set; } = new(1000f, 2000f, 300f);
        public float RotZ { get; set; }
        public float TargetYaw { get; set; }
        public int StateId => 1;
        public CubeCellMap Map;
        public ICubeCells Cubes => Map;
    }

    sealed class World
    {
        public readonly CubeCellMap Map = new();
        public readonly FurnishingStock Stock = new();
        public readonly CubeCraftState Craft;
        public readonly BuildHistory History;
        public readonly List<IOutPacket> Sent = new();
        public readonly List<BuildHistoryNote> Notes = new();
        public long Now = 1000, Mesos = 1000;
        public byte Refuse;
        public bool Silent, SilentHold;
        public CubeItemInfo Held;
        /// <summary>Runs before a hold is answered.</summary>
        public Action AtHold;
        /// <summary>Runs before a place is answered.</summary>
        public Action AtPlace;
        /// <summary>Runs before a turn is answered.</summary>
        public Action AtRotate;
        public readonly List<(long At, string What)> Times = new();
        readonly Queue<IOutPacket> inbox = new();
        long nextUid = 1000;

        public World(int plotMode = 0, long home = Me)
        {
            Map.SetHome(home, 10, 5, true, plotMode);
            Craft = new CubeCraftState { Owner = new Owner { Map = Map } };
            Craft.NewPc();
            Craft.ModelAttached();
            Craft.Set(2, 0, new CubeItemInfo { ItemId = Chair, InstanceId = 1, Count = 1 }, dead: false);
            Craft.BuildContext = new CubeBuildContext { AccountId = Me, Cubes = Map, ItemDataOf = DataOf, ObjectDataOf = ObjectOf };
            History = new BuildHistory(Craft, Stock, p => { Sent.Add(p); Times.Add((Now, p.GetType().Name)); inbox.Enqueue(p); }) { Say = Notes.Add, FreeRoom = () => Room };
            History.Tick(Now);
        }

        static ItemData DataOf(int id) => id switch
        {
            Note => new ItemData { InstallObjCode = 1 },
            Lamp => new ItemData { InstallObjCode = 2 },
            Gate => new ItemData { InstallObjCode = 3 },
            Maid => new ItemData { MaidElementId = 1 },
            Chair or Table => new ItemData(),
            _ => null,
        };

        static ObjectData ObjectOf(int code)
        {
            var d = new ObjectData();
            if (code == 1) { d.Config.Enabled = 1; d.Cube.Enabled = true; d.Cube.ControlType = 0xc; }
            if (code == 2) { d.Cube.Enabled = true; d.Cube.ControlType = 3; }
            if (code == 3) { d.Cube.Enabled = true; d.Cube.ControlType = 6; }
            return d;
        }

        public long Store(int item, int count, UgcLook look = null, long uid = 0)
        {
            if (Stock.StorageItems.FirstOrDefault(s => s.ItemId == item && (s.Look?.Uid ?? 0) == (look?.Uid ?? 0)) is { } has)
            {
                Stock.Apply(new FurnishingStorage(7, 0, 0, has.Uid, 0, 0, null, has.Count + count));
                return has.Uid;
            }
            if (uid == 0) uid = nextUid++;
            var it = new EquipItem { Id = item, Amount = count };
            if (look != null) { it.HasUgc = true; it.Ugc = look; }
            Stock.Apply(new FurnishingStorage(3, 0, item, uid, 1, 0, it, 0));
            return uid;
        }

        void Take(long uid)
        {
            var s = Stock.FindStored(uid);
            if (s.Count == 1) Stock.Apply(new FurnishingStorage(4, 0, 0, uid, 0, 0, null, 0));
            else Stock.Apply(new FurnishingStorage(7, 0, 0, uid, 0, 0, null, s.Count - 1));
        }

        /// <summary>Takes one stored piece away, as another client of the account would.</summary>
        public void Empty() => Take(Stock.StorageItems.First(s => s.Count > 0).Uid);

        bool Planner => Map.PlotMode is 1 or 3 || Room;

        /// <summary>A room where the server builds for free.</summary>
        public bool Room;

        public void ByHand(IOutPacket p)
        {
            Assert.That(History.Busy, Is.False, "the hand waits for a run");
            History.Sent(p);
            Answer(p);
        }

        public void HoldByHand(int item, long uid, UgcLook look = null)
        {
            Held = new CubeItemInfo { ItemId = item, InstanceId = uid, Count = 1, Look = look };
            Craft.SetCraftItem(Held);
        }

        public void Place(int key, float yaw = 0, byte mode = CubePlaceRequest.PlaceMode) => ByHand(new CubePlaceRequest(key, Held, yaw, mode));
        public void Remove(int key) => ByHand(new CubeRemoveRequest(key));
        public void Turn(int key) => ByHand(new CubeRotateRequest(key));

        static int Pack(int key)
        {
            foreach (var c in Keys) if (CubeCell.Key(c.X, c.Y, c.Z) == key) return (c.X & 0xff) | (c.Y & 0xff) << 8 | (c.Z & 0xff) << 16;
            throw new ArgumentException("no test cell");
        }

        public void PlaceAnswer(int who, int key, CubeItemInfo item, float yaw, byte mode)
        {
            var before = History.Before(Pack(key));
            var m = new ResponseCubePlace(mode, 0, who, Pack(key), Me, item, false, yaw);
            Craft.OnPlaceAnswer(m, Self, false);
            if (Map.Apply(m, _ => true)) History.After(before, mode, who == Self);
        }

        public void RemoveAnswer(int who, int key)
        {
            var before = History.Before(Pack(key));
            var m = new ResponseCubeRemove(0, who, Pack(key));
            Craft.OnRemoveAnswer(m, Self, false);
            if (Map.Apply(m)) History.After(before, ResponseCubeRemove.Mode, who == Self);
        }

        public void RotateAnswer(int who, int key, float yaw)
        {
            var before = History.Before(Pack(key));
            if (Map.Apply(new ResponseCubeRotate(0, who, Pack(key), yaw))) History.After(before, ResponseCubeRotate.Mode, who == Self);
        }

        bool Refused(byte mode)
        {
            if (Refuse == 0) return false;
            History.Refused(mode, Refuse);
            return true;
        }

        void Answer(IOutPacket p)
        {
            switch (p)
            {
                case CubeCraftModeRequest m:
                    if (!History.OnMode(m.Value)) Craft.SetCraftMode(m.Value);
                    break;
                case CubeCraftItemRequest h:
                    if (SilentHold) break;
                    AtHold?.Invoke();
                    Held = h.Item;
                    if (!History.OnHeld(h.Item)) Craft.SetCraftItem(h.Item);
                    break;
                case CubePlaceRequest c:
                {
                    if (Refused(c.Mode)) break;
                    AtPlace?.Invoke();
                    Assert.That(Held?.ItemId, Is.EqualTo(c.Item.ItemId), "the server places what it holds");
                    if (!Planner)
                    {
                        if (Stock.StorageItems.FirstOrDefault(s => s.ItemId == Held.ItemId && (s.Look?.Uid ?? 0) == (Held.Look?.Uid ?? 0) && s.Count > 0) is { } free) Take(free.Uid);
                        else
                        {
                            Mesos -= 100;
                            // a sale has its own answer first, with 0xa for a replace as well
                            History.Refused(ResponseCubePlace.ModePlace, ResponseCubePlace.ErrorNoText);
                        }
                        if (c.Mode == CubePlaceRequest.ReplaceMode) Back(c.CellKey);
                    }
                    PlaceAnswer(Self, c.CellKey, new CubeItemInfo { ItemId = Held.ItemId, InstanceId = nextUid++, Count = 1, Look = Held.Look }, c.Yaw, c.Mode);
                    break;
                }
                case CubeAttachRequest c:
                    Answer(new CubePlaceRequest(c.CellKey, c.Item, c.Angle, c.Mode == CubeAttachRequest.ReplaceMode ? CubePlaceRequest.ReplaceMode : CubePlaceRequest.PlaceMode));
                    break;
                case CubeRemoveRequest c:
                    if (Refused(ResponseCubeRemove.Mode)) break;
                    if (!Planner) Back(c.CellKey);
                    RemoveAnswer(Self, c.CellKey);
                    break;
                case CubeRotateRequest c:
                    AtRotate?.Invoke();
                    if (Refused(ResponseCubeRotate.Mode)) break;
                    Map.TryRotation(c.CellKey, out float was);
                    RotateAnswer(Self, c.CellKey, (was + 90f) % 360f);
                    break;
            }
        }

        void Back(int key)
        {
            if (Map.TryCubeItemAtKey(key, out var i) && i.ItemId != 0) Store(i.ItemId, 1, i.Look);
        }

        /// <summary>Frames of 16 ms; every request is answered one frame later.</summary>
        public void Run(int ms = 6000)
        {
            for (int t = 0; t < ms; t += 16)
            {
                Now += 16;
                int due = inbox.Count;
                if (Silent) inbox.Clear();
                else while (due-- > 0) Answer(inbox.Dequeue());
                History.Tick(Now);
            }
        }

        public void Undo(int ms = 6000) { Assert.That(History.Undo(), Is.True); Run(ms); }
        public void Redo(int ms = 6000) { Assert.That(History.Redo(), Is.True); Run(ms); }

        public string Cells() => string.Join(" ", Keys.Select(c => CubeCell.Key(c.X, c.Y, c.Z)).Where(k => Map.HasCubeAtKey(k)).Select(k =>
        {
            Map.TryCubeItemAtKey(k, out var i);
            Map.TryRotation(k, out float r);
            return $"{k:x}:{i.ItemId}/{i.Look?.Uid ?? 0}@{r:0}";
        }));

        public string Storage() => string.Join(" ", Stock.StorageItems.Where(s => s.Count > 0).OrderBy(s => s.ItemId).ThenBy(s => s.Look?.Uid ?? 0).Select(s => $"{s.ItemId}/{s.Look?.Uid ?? 0}x{s.Count}"));

        /// <summary>The edits of a run (the holds left out), as sent.</summary>
        public string[] Edits(int from = 0) => Sent.Skip(from).Where(p => p is not (CubeCraftItemRequest or CubeCraftModeRequest)).Select(Hex).ToArray();
        public string[] All(int from = 0) => Sent.Skip(from).Select(Hex).ToArray();
    }

    static readonly (int X, int Y, int Z)[] Keys = Enumerable.Range(0, 60).Select(i => (i % 8 + 1, i / 8 + 1, 1)).ToArray();
    static int Key(int i) => CubeCell.Key(Keys[i].X, Keys[i].Y, Keys[i].Z);

    static string Hex(IOutPacket p)
    {
        Assert.That(p.Op, Is.EqualTo(Outbound.RequestCube));
        var w = new ByteWriter(64);
        p.Write(w);
        return Convert.ToHexString(w.ToArray());
    }

    static CubeItemInfo Info(int item, long uid, UgcLook look = null) => new() { ItemId = item, InstanceId = uid, Count = 1, Look = look };

    static World Stored(int chairs = 5, int tables = 0, int plotMode = 0)
    {
        var w = new World(plotMode);
        long c = w.Store(Chair, chairs);
        if (tables > 0) w.Store(Table, tables);
        w.HoldByHand(Chair, c);
        return w;
    }

    [Test]
    public void APlacedPieceIsTakenBackAndPlacedAgain()
    {
        var w = Stored();
        w.Place(Key(0), 90);
        string cells = w.Cells(), storage = w.Storage();
        w.Undo();
        Assert.That(w.All(), Is.EqualTo(new[] { Hex(new CubeRemoveRequest(Key(0))) }), "a removal needs no held piece");
        Assert.That(w.Cells(), Is.Empty);
        Assert.That(w.Storage(), Is.EqualTo($"{Chair}/0x5"));
        int at = w.Sent.Count;
        w.Redo();
        var held = Info(Chair, 1000);
        Assert.That(w.All(at), Is.EqualTo(new[]
        {
            Hex(new CubeCraftItemRequest(held)), Hex(new CubePlaceRequest(Key(0), held, 90)), Hex(new CubeCraftItemRequest(w.Craft.Current.Item)),
        }), "hold, place, and the player's own piece again");
        Assert.That((w.Cells(), w.Storage(), w.Mesos), Is.EqualTo((cells, storage, 1000L)));
        Assert.That(w.Notes, Is.Empty);
    }

    [Test]
    public void ARemovedPieceComesBackAsItStood()
    {
        var w = Stored();
        w.Place(Key(0), 180);
        string cells = w.Cells();
        w.Remove(Key(0));
        int at = w.Sent.Count;
        w.Undo();
        Assert.That(w.Edits(at), Is.EqualTo(new[] { Hex(new CubePlaceRequest(Key(0), Info(Chair, 1000), 180)) }));
        Assert.That(w.Cells(), Is.EqualTo(cells));
        at = w.Sent.Count;
        w.Redo();
        Assert.That(w.All(at), Is.EqualTo(new[] { Hex(new CubeRemoveRequest(Key(0))) }));
        Assert.That(w.Cells(), Is.Empty);
        Assert.That(w.Mesos, Is.EqualTo(1000));
    }

    [Test]
    public void AReplacedPieceIsReplacedBack()
    {
        var w = Stored(tables: 1);
        w.Place(Key(0), 90);
        string first = w.Cells();
        w.HoldByHand(Table, 1001);
        w.Place(Key(0), 270, CubePlaceRequest.ReplaceMode);
        string second = w.Cells(), storage = w.Storage();
        w.Undo();
        Assert.That(w.Edits(), Is.EqualTo(new[] { Hex(new CubePlaceRequest(Key(0), Info(Chair, 1000), 90, CubePlaceRequest.ReplaceMode)) }));
        Assert.That(w.Cells(), Is.EqualTo(first));
        w.Redo();
        Assert.That(((CubePlaceRequest)w.Sent.Last(p => p is CubePlaceRequest)).Mode, Is.EqualTo(CubePlaceRequest.ReplaceMode));
        Assert.That((w.Cells(), w.Storage(), w.Mesos), Is.EqualTo((second, storage, 1000L)));
        Assert.That(w.Held.ItemId, Is.EqualTo(Table), "the server holds the player's piece again");
    }

    [Test]
    public void ATurnIsTurnedOnToWhereItWas()
    {
        var w = Stored();
        w.Place(Key(0), 90);
        w.Turn(Key(0));
        string turned = w.Cells();
        w.Undo();
        Assert.That(w.All(), Is.EqualTo(Enumerable.Repeat(Hex(new CubeRotateRequest(Key(0), true)), 3)), "the server turns one way only");
        Assert.That(w.Cells(), Does.EndWith("@90"));
        int at = w.Sent.Count;
        w.Redo();
        Assert.That(w.All(at), Is.EqualTo(new[] { Hex(new CubeRotateRequest(Key(0), true)) }));
        Assert.That(w.Cells(), Is.EqualTo(turned));
        Assert.That(w.History.UndoCount, Is.EqualTo(2));
    }

    /// <summary>An undo that was not meant comes back with one redo, whatever the change was: the same piece at the same place with the
    /// same turn, nothing taken from the storage or paid, and the list as long as before.</summary>
    [Test]
    public void AnUndoThatWasNotMeantComesBackWithOneRedo([Values("placed", "removed", "replaced", "turned", "moved")] string last)
    {
        var w = Stored(tables: 1);
        w.Place(Key(0), 90);
        w.Place(Key(1), 180);
        w.Place(Key(2), 270);
        switch (last)
        {
            case "removed": w.Remove(Key(1)); break;
            case "replaced": w.HoldByHand(Table, 1001); w.Place(Key(1), 0, CubePlaceRequest.ReplaceMode); break;
            case "turned": w.Turn(Key(1)); break;
            case "moved": w.Remove(Key(1)); w.Place(Key(9), 90); break;
        }
        var built = (w.Cells(), w.Storage(), w.Mesos, w.History.UndoCount);
        w.Undo();
        Assert.That(w.Cells(), Is.Not.EqualTo(built.Item1));
        w.Redo();
        Assert.That((w.Cells(), w.Storage(), w.Mesos, w.History.UndoCount), Is.EqualTo(built));
        Assert.That((w.History.CanRedo, w.Notes.Count), Is.EqualTo((false, 0)));
    }

    [Test]
    public void AMoveIsItsRemovalAndItsPlace()
    {
        var w = Stored(1);
        w.Place(Key(0), 90);
        string first = w.Cells();
        w.Remove(Key(0));
        w.Place(Key(1), 180);
        string moved = w.Cells();
        w.Undo();
        w.Undo();
        Assert.That(w.Cells(), Is.EqualTo(first));
        w.Redo();
        w.Redo();
        Assert.That(w.Cells(), Is.EqualTo(moved));
        Assert.That(w.Mesos, Is.EqualTo(1000));
    }

    [Test]
    public void TenPiecesBackAndAgainInOneGoCostNothing()
    {
        var w = Stored(10);
        string empty = w.Storage();
        for (int i = 0; i < 10; i++) w.Place(Key(i), i * 90 % 360);
        string cells = w.Cells(), storage = w.Storage();
        for (int i = 0; i < 20; i++) w.History.Undo();      // twenty fast presses, ten steps
        w.Run(20000);
        Assert.That((w.Cells(), w.Storage()), Is.EqualTo(("", empty)));
        Assert.That(w.Sent, Has.Count.EqualTo(10), "one removal a step, no more");
        for (int i = 0; i < 20; i++) w.History.Redo();
        w.Run(20000);
        Assert.That((w.Cells(), w.Storage(), w.Mesos), Is.EqualTo((cells, storage, 1000L)));
        var edits = w.Times.Where(t => t.What is not (nameof(CubeCraftItemRequest) or nameof(CubeCraftModeRequest))).Select(t => t.At).ToArray();
        Assert.That(edits, Has.Length.EqualTo(20));
        Assert.That(edits.Zip(edits.Skip(1), (a, b) => b - a), Has.All.GreaterThanOrEqualTo(BuildHistory.EditMs));
        Assert.That(w.Notes, Is.Empty);
    }

    [Test]
    public void ThePressesTheOtherWayTakeBackTheOnesThatWait()
    {
        var w = Stored();
        for (int i = 0; i < 4; i++) w.Place(Key(i));
        for (int i = 0; i < 3; i++) w.History.Undo();
        w.Run(32);                                           // the first is on its way
        Assert.That(w.Sent, Has.Count.EqualTo(1));
        w.History.Redo();
        w.History.Redo();
        w.Run();
        Assert.That((w.History.UndoCount, w.History.RedoCount), Is.EqualTo((3, 1)), "one of the three was done");
        w.History.Undo();
        w.Run(32);
        w.History.Redo();                                    // the running one, back again
        w.Run();
        Assert.That((w.History.UndoCount, w.History.RedoCount), Is.EqualTo((3, 1)));
        Assert.That(w.Mesos, Is.EqualTo(1000));
    }

    [Test]
    public void ABoughtPieceGoesToTheStorageAndTheLineSaysTheMoneyIsGone()
    {
        var w = new World();
        w.HoldByHand(Chair, 0);
        w.Place(Key(0));
        w.Place(Key(1));
        Assert.That(w.Mesos, Is.EqualTo(800));
        w.Undo();
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.BoughtStays }));
        w.Undo();
        Assert.That(w.Notes, Has.Count.EqualTo(1), "said once");
        Assert.That((w.Storage(), w.Mesos), Is.EqualTo(($"{Chair}/0x2", 800L)));
        w.Redo();
        w.Redo();
        Assert.That((w.Storage(), w.Mesos), Is.EqualTo(("", 800L)), "again from the storage");
        w.Undo();
        Assert.That(w.Notes, Has.Count.EqualTo(1), "from the storage: nothing was bought");
        w.Place(Key(2));
        w.Place(Key(3));
        w.Undo();
        Assert.That(w.Notes, Has.Count.EqualTo(2), "the next purchase says it again");
    }

    [Test]
    public void ABoughtReplacementIsOneStep()
    {
        var w = Stored(1);
        w.Place(Key(0), 90);
        string before = w.Cells();
        w.HoldByHand(Table, 0);
        w.Place(Key(0), 90, CubePlaceRequest.ReplaceMode);
        Assert.That((w.Mesos, w.History.UndoCount), Is.EqualTo((900L, 2)));
        string after = w.Cells();
        w.Undo();
        Assert.That((w.Cells(), w.Mesos), Is.EqualTo((before, 900L)));
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.BoughtStays }));
        w.Redo();
        Assert.That((w.Cells(), w.Mesos), Is.EqualTo((after, 900L)));
    }

    [Test]
    public void ASaleTheListDidNotExpectIsStillSaidAsBought()
    {
        var w = Stored(1);
        var ask = new CubePlaceRequest(Key(0), w.Held, 0, CubePlaceRequest.PlaceMode);
        w.History.Sent(ask);
        w.History.Refused(ResponseCubePlace.ModePlace, ResponseCubePlace.ErrorNoText);
        w.PlaceAnswer(Self, Key(0), Info(Chair, 900), 0, CubePlaceRequest.PlaceMode);
        Assert.That(w.History.UndoCount, Is.EqualTo(1));
        w.Undo();
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.BoughtStays }));
    }

    [Test]
    public void ARunThatIsSoldSomethingStopsAfterThatStep()
    {
        var w = Stored(3);
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        for (int i = 0; i < 3; i++) w.Undo();
        w.AtPlace = () => { while (w.Stock.StorageItems.Any(s => s.Count > 0)) w.Empty(); };
        for (int i = 0; i < 3; i++) w.History.Redo();
        w.Run();
        Assert.That(w.Mesos, Is.EqualTo(900), "one, by a storage that changed on the way");
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((1, 2, false)));
    }

    [Test]
    public void ItNeverBuysAPieceThatLeftTheStorage()
    {
        var w = Stored(1);
        w.Place(Key(0));
        w.Remove(Key(0));
        w.Stock.Apply(new FurnishingStorage(4, 0, 0, w.Stock.StorageItems.First().Uid, 0, 0, null, 0));   // sold, or placed elsewhere
        w.Undo();
        Assert.That(w.Sent, Is.Empty);
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.NotStored }));
        Assert.That((w.Mesos, w.History.UndoCount), Is.EqualTo((1000L, 1)), "the step is gone, the one before is next");
    }

    [Test]
    public void ThePieceIsLookedForAgainWhenItIsHeld()
    {
        var w = Stored(1);
        w.Place(Key(0));
        w.Remove(Key(0));
        w.AtHold = () => { w.AtHold = null; w.Stock.Apply(new FurnishingStorage(4, 0, 0, w.Stock.StorageItems.First().Uid, 0, 0, null, 0)); };
        w.Undo();
        Assert.That(w.Edits(), Is.Empty, "gone between the hold and the place");
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.NotStored }));
        Assert.That((w.Mesos, w.History.Busy), Is.EqualTo((1000L, false)));
    }

    [Test]
    public void APieceThatComesBackLateIsWaitedFor()
    {
        var w = Stored(1);
        w.Place(Key(0));
        w.Remove(Key(0));
        w.Stock.Apply(new FurnishingStorage(1, 0, 0, 0, 0, 0, null, 0));
        w.History.Undo();
        w.Run(500);
        Assert.That(w.Sent, Is.Empty);
        w.Store(Chair, 1);
        w.Run();
        Assert.That(w.Edits(), Has.Length.EqualTo(1));
        Assert.That(w.Mesos, Is.EqualTo(1000));
    }

    [Test]
    public void ADesignedPieceComesBackWithItsDesignOnly()
    {
        var look = new UgcLook { Uid = 900 };
        var w = Stored(3);
        long own = w.Store(Chair, 1, look);
        w.HoldByHand(Chair, own, look);
        w.Place(Key(0), 90);
        string cells = w.Cells();
        w.Remove(Key(0));
        w.Undo();
        Assert.That(w.Cells(), Is.EqualTo(cells).And.Contain("/900@"));
        w.Redo();
        var back = w.Stock.StorageItems.First(s => s.Look != null);
        w.Stock.Apply(new FurnishingStorage(4, 0, 0, back.Uid, 0, 0, null, 0));
        w.Undo();
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.NotStored }), "a plain chair is no stand-in for it");
        Assert.That(w.Cells(), Is.Empty);
    }

    [Test]
    public void APlannerPlacesWithoutStorage([Values(1, 3)] int plotMode)
    {
        var w = new World(plotMode);
        w.HoldByHand(Chair, 0);
        w.Place(Key(0), 90);
        string cells = w.Cells();
        w.Undo();
        w.Redo();
        Assert.That((w.Cells(), w.Storage(), w.Mesos), Is.EqualTo((cells, "", 1000L)));
        Assert.That(w.Notes, Is.Empty);
    }

    [TestCase(CubeAttachRequest.AttachMode, 1)]
    [TestCase(CubeAttachRequest.ReplaceMode, 2)]
    public void APieceHungOnAWallIsAStepLikeAnyOther(byte mode, int steps)
    {
        var w = Stored(tables: 1);
        if (steps == 2) w.Place(Key(0));
        string before = w.Cells();
        w.HoldByHand(Table, 1001);
        w.ByHand(new CubeAttachRequest(Key(0), w.Held, 270, 3, mode));
        string cells = w.Cells(), storage = w.Storage();
        Assert.That(w.History.UndoCount, Is.EqualTo(steps));
        w.Undo();
        Assert.That(w.Cells(), Is.EqualTo(before));
        w.Redo();
        Assert.That((w.Cells(), w.Storage(), w.Mesos), Is.EqualTo((cells, storage, 1000L)));
        Assert.That(w.Notes, Is.Empty);
    }

    [Test]
    public void AFreeRoomNeitherBuysNorStores()
    {
        var w = new World { Room = true };
        w.HoldByHand(Chair, 0);
        w.Place(Key(0), 90);
        w.HoldByHand(Table, 0);
        w.Place(Key(0), 0, CubePlaceRequest.ReplaceMode);
        w.Remove(Key(0));
        for (int i = 0; i < 3; i++) w.Undo();
        Assert.That((w.Cells(), w.History.RedoCount), Is.EqualTo(("", 3)));
        w.Redo();
        w.Redo();
        Assert.That(w.Cells(), Is.Not.Empty);
        Assert.That((w.Storage(), w.Mesos), Is.EqualTo(("", 1000L)));
        Assert.That(w.Notes, Is.Empty, "nothing was bought and nothing is missing");
    }

    [Test]
    public void ARefusedActionIsNoStep([Values(CubePlaceRequest.PlaceMode, ResponseCubeRemove.Mode, ResponseCubeRotate.Mode)] byte mode)
    {
        var w = Stored();
        w.Place(Key(0));
        w.Refuse = 4;
        if (mode == ResponseCubeRemove.Mode) w.Remove(Key(0));
        else if (mode == ResponseCubeRotate.Mode) w.Turn(Key(0));
        else w.Place(Key(1));
        w.Refuse = 0;
        Assert.That(w.History.UndoCount, Is.EqualTo(1));
        w.Undo();
        Assert.That(w.Cells(), Is.Empty);
    }

    [Test]
    public void ARefusedUndoStopsThereAndKeepsTheStep()
    {
        var w = Stored();
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        w.Refuse = 4;
        w.History.Undo();
        w.History.Undo();
        w.Undo();
        Assert.That(w.Sent, Has.Count.EqualTo(1), "the presses behind it are dropped");
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((3, 0, false)));
        w.Refuse = 0;
        w.Undo();
        Assert.That(w.History.UndoCount, Is.EqualTo(2));
    }

    /// <summary>A turn back takes up to three requests. Where the server refuses one of them the piece stands turned part of the way: the step
    /// stays, and the next press turns the rest.</summary>
    [Test]
    public void ATurnRefusedPartOfTheWayGoesOnWithTheNextPress([Values(1, 2, 3)] int refused)
    {
        var w = Stored();
        w.Place(Key(0), 90);
        w.Turn(Key(0));
        int turns = 0;
        w.AtRotate = () => w.Refuse = (byte)(++turns == refused ? 4 : 0);
        w.Undo();
        Assert.That(w.Cells(), Does.EndWith("@" + (180 + 90 * (refused - 1)) % 360), "it stays as it stands");
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((2, 0, false)));
        w.AtRotate = null;
        w.Refuse = 0;
        int at = w.Sent.Count;
        w.Undo();
        Assert.That(w.All(at), Is.EqualTo(Enumerable.Repeat(Hex(new CubeRotateRequest(Key(0), true)), 4 - refused)), "only what is left of the way");
        Assert.That(w.Cells(), Does.EndWith("@90"));
        Assert.That(w.Notes, Is.Empty);
        w.Undo();
        Assert.That(w.Cells(), Is.Empty, "and the steps before it are still there");
    }

    [Test]
    public void ARefusedPlaceGivesThePlayersPieceBack()
    {
        var w = Stored(tables: 1);
        w.Place(Key(0));
        w.Remove(Key(0));
        w.HoldByHand(Table, 1001);
        w.Refuse = 4;
        w.Undo();
        Assert.That((w.Held.ItemId, w.Craft.Current.Item.ItemId, w.History.UndoCount), Is.EqualTo((Table, Table, 2)));
    }

    [Test]
    public void ANewChangeEmptiesTheRedoList()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Undo();
        Assert.That(w.History.CanRedo, Is.True);
        w.Place(Key(1));
        Assert.That(w.History.CanRedo, Is.False);
        Assert.That(w.History.Redo(), Is.False);
    }

    [Test]
    public void SomebodyElsesChangeSkipsTheStep()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Place(Key(1));
        w.RemoveAnswer(Somebody, Key(1));
        w.PlaceAnswer(Somebody, Key(1), Info(Chair, 4000), 0, ResponseCubePlace.ModePlace);
        w.Undo();
        Assert.That(w.Sent, Is.Empty, "the same piece again is still theirs");
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.ChangedSince }));
        w.Undo();
        Assert.That(w.Edits(), Is.EqualTo(new[] { Hex(new CubeRemoveRequest(Key(0))) }));
        w.RotateAnswer(Somebody, Key(0), 90);
        Assert.That(w.History.UndoCount, Is.Zero);
    }

    [TestCase(Note), TestCase(Maid), TestCase(Gate)]
    public void APieceWithAStateOfItsOwnIsNoStep(int item)
    {
        var w = Stored();
        w.Place(Key(1));
        w.HoldByHand(item, w.Store(item, 1));
        w.Place(Key(0));
        w.Undo();
        Assert.That(w.Sent, Is.Empty);
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.KeepsState }));
        w.Undo();
        Assert.That(w.Edits(), Is.EqualTo(new[] { Hex(new CubeRemoveRequest(Key(1))) }), "the press after it goes on");
    }

    [Test]
    public void ItsTurnIsAStepAndALampIsOneToo()
    {
        var w = Stored();
        w.HoldByHand(Note, w.Store(Note, 1));
        w.Place(Key(0));
        w.Turn(Key(0));
        w.Undo();
        Assert.That(w.Cells(), Does.EndWith("@0"));
        w.HoldByHand(Lamp, w.Store(Lamp, 1));
        w.Place(Key(1));
        w.Undo();
        Assert.That(w.Notes, Is.Empty);
        Assert.That(w.Map.HasCubeAtKey(Key(1)), Is.False);
    }

    [Test]
    public void AHelperTakesBackAPlaceButNeverPaysOne()
    {
        var w = new World(home: Other);
        w.HoldByHand(Chair, w.Store(Chair, 5));
        w.Place(Key(0));
        w.Undo();
        Assert.That(w.Cells(), Is.Empty);
        Assert.That(w.History.CanRedo, Is.False);
        w.Place(Key(0));
        w.Remove(Key(0));
        int at = w.Sent.Count;
        w.Undo();
        Assert.That(w.Sent, Has.Count.EqualTo(at));
        Assert.That(w.Notes.Last(), Is.EqualTo(BuildHistoryNote.OwnerOnly));
    }

    [Test]
    public void TheMapsOwnCubeUnderAPieceComesBack()
    {
        var w = Stored();
        w.Map.AddMapCube(Key(0));
        w.Place(Key(0), 90, CubePlaceRequest.ReplaceMode);
        string cells = w.Cells();
        w.Undo();
        Assert.That(w.Edits(), Is.EqualTo(new[] { Hex(new CubeRemoveRequest(Key(0))) }));
        w.Redo();
        Assert.That(w.Cells(), Is.EqualTo(cells));
    }

    static readonly (string Name, Action<World> Do)[] Resets =
    {
        ("the end of the build mode", w => w.Craft.Set(0, 0, null, dead: false)),
        ("a new pc", w => w.Craft.NewPc()),
        ("another map", w => w.Craft.BuildContext = new CubeBuildContext { AccountId = Me, Cubes = new CubeCellMap() }),
        ("the planner", w => w.Map.SetHome(Me, 10, 5, true, 1)),
        ("a resize or a hold", w => w.History.Reset()),
        ("a clear or a layout", w => w.RemoveAnswer(Self, Key(1))),
    };

    [Test]
    public void TheListEndsWithTheSession([Range(0, 5)] int which)
    {
        var w = Stored();
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        w.Undo();
        int at = w.Sent.Count;
        Resets[which].Do(w);
        w.Run(100);
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((0, 0, false)), Resets[which].Name);
        Assert.That(w.History.Undo() || w.History.Redo(), Is.False);
        w.Run(100);
        Assert.That(w.Sent, Has.Count.EqualTo(at));
    }

    [Test]
    public void AResetInTheMiddleOfARunSendsNoMoreEdits([Range(0, 5)] int which)
    {
        var w = Stored();
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        for (int i = 0; i < 3; i++) w.Remove(Key(i));
        w.History.Undo();
        w.History.Undo();
        w.Run(16);
        Assert.That(w.Sent.Last(), Is.TypeOf<CubeCraftItemRequest>());
        if (which == 5) w.PlaceAnswer(Self, Key(7), Info(Chair, 4000), 0, ResponseCubePlace.ModePlace);
        else Resets[which].Do(w);
        w.Run();
        Assert.That(w.Edits(), Is.Empty, Resets[which].Name);
        Assert.That((w.History.UndoCount, w.History.Busy), Is.EqualTo((0, false)));
    }

    [Test]
    public void ALateHoldAnswerNeverReachesTheBuildTool()
    {
        var w = Stored(tables: 1);
        w.Place(Key(0));
        w.Remove(Key(0));
        w.HoldByHand(Table, 1001);
        w.SilentHold = true;
        w.Undo(20000);
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.NoAnswer }));
        Assert.That((w.History.Busy, w.History.UndoCount), Is.EqualTo((false, 0)));
        Assert.That(w.History.OnHeld(Info(Table, 1001)), Is.True, "the restore's");
        w.Craft.Current.RequestPending = true;
        Assert.That(w.History.OnHeld(Info(Chair, 1000)), Is.False, "picked by hand");
        Assert.That(w.Mesos, Is.EqualTo(1000));
    }

    [Test]
    public void WithoutAnAnswerTheListIsGiven()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Place(Key(1));
        w.Silent = true;
        w.Undo();
        Assert.That(w.Notes, Is.EqualTo(new[] { BuildHistoryNote.NoAnswer }));
        Assert.That(w.History.CanUndo, Is.False);
    }

    [Test]
    public void AnEditByHandWhoseAnswerIsLateIsStillAStep([Values("placed", "removed", "turned")] string late, [Values(4000, 6000, 20000)] int ms)
    {
        var w = Stored();
        w.Place(Key(0));
        w.Place(Key(1));
        string before = w.Cells();
        w.History.Sent(late switch
        {
            "placed" => new CubePlaceRequest(Key(2), w.Held, 0, CubePlaceRequest.PlaceMode),
            "removed" => new CubeRemoveRequest(Key(1)),
            _ => new CubeRotateRequest(Key(1)),
        });
        w.Run(ms);
        if (late == "placed") w.PlaceAnswer(Self, Key(2), Info(Chair, 4000), 0, ResponseCubePlace.ModePlace);
        else if (late == "removed") w.RemoveAnswer(Self, Key(1));
        else w.RotateAnswer(Self, Key(1), 90);
        Assert.That((w.History.UndoCount, w.History.Busy), Is.EqualTo((3, false)));
        w.Undo();
        Assert.That(w.Cells(), Is.EqualTo(before));
        Assert.That(w.History.UndoCount, Is.EqualTo(2));
        Assert.That(w.Notes, Is.Empty);
    }

    [Test]
    public void ALateAnswerDuringARunLetsTheRunningStepEndAndStops()
    {
        var w = Stored();
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        w.Remove(Key(2));
        w.History.Sent(new CubePlaceRequest(Key(3), w.Held, 0, CubePlaceRequest.PlaceMode));
        w.Run(6000);
        w.History.Undo();
        w.History.Undo();
        w.SilentHold = true;
        w.Run(100);
        w.PlaceAnswer(Self, Key(3), Info(Chair, 4000), 0, ResponseCubePlace.ModePlace);
        Assert.That(w.History.UndoCount, Is.EqualTo(5));
        w.SilentHold = false;
        w.History.OnHeld(((CubeCraftItemRequest)w.Sent.Last(p => p is CubeCraftItemRequest)).Item);
        w.Run();
        Assert.That(w.Edits(), Has.Length.EqualTo(1), "the second press is dropped");
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((4, 1, false)));
    }

    [Test]
    public void ASaleDuringARunStopsItAlsoWhileALatePlaceIsOut()
    {
        var w = Stored();
        for (int i = 0; i < 3; i++) w.Place(Key(i));
        for (int i = 0; i < 3; i++) w.Remove(Key(i));
        w.History.Sent(new CubePlaceRequest(Key(3), w.Held, 0, CubePlaceRequest.PlaceMode));
        w.Run(6000);
        w.AtPlace = () => { while (w.Stock.StorageItems.Any(s => s.Count > 0)) w.Empty(); };
        for (int i = 0; i < 3; i++) w.History.Undo();
        w.Run();
        Assert.That(w.Edits(), Has.Length.EqualTo(1));
        Assert.That(w.Mesos, Is.EqualTo(900), "the one the server sold in between");
    }

    [Test]
    public void ARequestThatWasNeverAnsweredIsForgottenInTheEnd()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Place(Key(1));
        w.History.Sent(new CubeRemoveRequest(Key(1)));
        w.Run(40000);
        w.RemoveAnswer(Self, Key(1));      // a clear in the player's name
        Assert.That(w.History.UndoCount, Is.Zero);
    }

    [Test]
    public void ItWaitsForThePlayersOwnRequest()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Craft.Current.RequestPending = true;
        w.History.Undo();
        w.Run(500);
        Assert.That(w.Sent, Is.Empty);
        w.Craft.Current.RequestPending = false;
        w.Run(500);
        Assert.That(w.Sent, Has.Count.EqualTo(1));
    }

    [Test]
    public void ADeadBuilderOrAHeldLiftTakesNoPress()
    {
        var w = Stored();
        w.Place(Key(0));
        bool dead = true;
        w.History.Dead = () => dead;
        Assert.That(w.History.Undo(), Is.False);
        dead = false;
        w.Craft.SetCraftMode(2);
        Assert.That(w.History.Undo(), Is.False);
        w.Run();
        Assert.That(w.Sent, Is.Empty);
    }

    [Test]
    public void BuildingByHandDropsThePressesThatWait()
    {
        var w = Stored();
        for (int i = 0; i < 4; i++) w.Place(Key(i));
        for (int i = 0; i < 4; i++) w.History.Undo();
        w.Run(16);
        w.History.StopAfterThis();
        w.Run();
        Assert.That((w.History.UndoCount, w.History.RedoCount, w.History.Busy), Is.EqualTo((3, 1, false)));
    }

    [Test]
    public void TheListIsNoLongerThanItsCap()
    {
        var w = Stored(60);
        for (int i = 0; i < 55; i++) w.Place(Key(i));
        Assert.That(w.History.UndoCount, Is.EqualTo(BuildHistory.MaxSteps));
    }

    [Test]
    public void AFrameAtRestAllocatesNothing()
    {
        var w = Stored();
        w.Place(Key(0));
        w.Run(100);
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) w.History.Tick(w.Now + i);
        Assert.That(GC.GetAllocatedBytesForCurrentThread() - before, Is.Zero);
    }
}
