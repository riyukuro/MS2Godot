using System;
using System.Collections.Generic;
using System.Numerics;
using Maple2.PacketLib.Tools;
using Ms2.Formats.World;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Items;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>The cube edits of the craft's cell: the attach (FUN_1410aded0), the rotate (RemoveCube @0x1410ab5c0), the
/// remove with its confirm boxes (FUN_140ef3840, FUN_1410abb40), the home action (FUN_1410ac540) and FUN_1410c6980.</summary>
public class CubeEditTests
{
    const long Acct = 1001, Other = 2002;
    const int Held = 50100001, Plain = 50200001, Wall = 50200002, Bank = 50300004, Doll = 50300002, Password = 50300006,
        Trigger = 50300001, Forbid = 50300009, Config = 50300010, Attachable = 50400001, Other2 = 50400002;
    const int BankObj = 7104, DollObj = 7102, PasswordObj = 7106, TriggerObj = 7101, ForbidObj = 7109, ConfigObj = 7110;

    sealed class Owner : ICubeCraftOwner
    {
        public bool IsLocal { get; set; } = true;
        public Vector3 Point { get; set; } = new(1000f, 2000f, 300f);
        public float RotZ { get; set; }
        public float TargetYaw { get; set; }
        public int StateId { get; set; } = 1;
        public ICubeCells Cubes { get; set; }
    }

    static readonly Dictionary<int, ItemData> Items = new()
    {
        [Held] = new ItemData(),
        [Plain] = new ItemData(),
        [Wall] = new ItemData { InstallWall = 1 },
        [Bank] = new ItemData { InstallObjCode = BankObj },
        [Doll] = new ItemData { InstallObjCode = DollObj },
        [Password] = new ItemData { InstallObjCode = PasswordObj },
        [Trigger] = new ItemData { InstallObjCode = TriggerObj },
        [Forbid] = new ItemData { InstallObjCode = ForbidObj },
        [Config] = new ItemData { InstallObjCode = ConfigObj },
        [Attachable] = new ItemData { InstallAttachable = 1 },
        [Other2] = new ItemData { InstallAttachable = 1 },
    };

    static ObjectData Function(int controlType, int uiFunction)
    {
        var o = new ObjectData();
        o.Cube.Enabled = true;
        o.Cube.ControlType = controlType;
        o.Cube.UiFunction = uiFunction;
        return o;
    }

    static readonly Dictionary<int, ObjectData> Objects = new()
    {
        [BankObj] = Function(3, 4),
        [DollObj] = Function(3, 2),
        [PasswordObj] = Function(3, 6),
        [TriggerObj] = Function(3, 1),
        [ForbidObj] = ForbidJump(),
        [ConfigObj] = Configurable(),
    };

    static ObjectData ForbidJump()
    {
        var o = Function(2, 0);
        o.Cube.ForbidJump = 1;
        return o;
    }

    static ObjectData Configurable()
    {
        var o = new ObjectData();
        o.Config.Enabled = 1;
        return o;
    }

    static ItemData ItemOf(int id) => Items.TryGetValue(id, out var d) ? d : null;
    static ObjectData ObjectOf(int code) => Objects.TryGetValue(code, out var o) ? o : null;

    CubeCellMap map;
    Owner owner;
    CubeCraftState craft;
    HousingState housing;
    int key;
    (int X, int Y, int Z) cell;

    CubeCraftState Craft(int craftMode, int heldItem = Held, int plotMode = 0)
    {
        map = new CubeCellMap { ItemDataOf = ItemOf };
        map.SetHome(Acct, 10, 5, hasInfo: true, plotMode: plotMode);
        map.Plots.Apply(new LoadCubesPlots(LoadCubesPlots.ModeOwners, Array.Empty<(int, byte)>(),
            new[] { new LoadCubesPlots.PlotOwner(1, 0, "", Acct), new LoadCubesPlots.PlotOwner(2, 0, "", Other) },
            Array.Empty<LoadCubesPlots.PlotSale>()));
        housing = new HousingState();
        owner = new Owner { Cubes = map };
        craft = new CubeCraftState { Owner = owner };
        craft.BuildContext = new CubeBuildContext
        {
            HasLocalPc = true, AccountId = Acct, HasCraft = true, CraftMode = craftMode, Cubes = map,
            ItemDataOf = ItemOf, ObjectDataOf = ObjectOf, Housing = housing,
        };
        craft.NewPc();
        craft.ModelAttached();
        craft.Set(2, craftMode, new CubeItemInfo { ItemId = heldItem, InstanceId = 77, Count = 1 }, dead: false);
        key = CubeCell.Key(craft.Current.Cell);
        cell = CubeCell.Of(craft.Current.Cell);
        return craft;
    }

    void Put(int itemId, int group = 1, float rotation = 0, long uid = 0) => PutAt(key, itemId, group, rotation, uid);

    void PutAt(int at, int itemId, int group = 1, float rotation = 0, long uid = 0) =>
        Assert.That(map.Place(at, new CubeItemInfo { ItemId = itemId, InstanceId = uid, Count = 1 }, id => ItemOf(id) != null, rotation, group), Is.True);

    static byte[] Bytes(IOutPacket p)
    {
        var w = new ByteWriter();
        p.Write(w);
        return w.ToArray();
    }

    // ---- FUN_1410c6980 (cubemapinformationservice_3.cpp:2223-2247)

    [Test]
    public void MayEditNeedsThePlotOwnerInModesThreeAndFour()
    {
        Craft(0);
        Put(Plain, group: 2);
        Assert.That(map.TryTraits(key, out var t), Is.True);
        var c = craft.BuildContext;
        Assert.That(CubeCraftState.MayEdit(c, t, 3), Is.False);
        Assert.That(CubeCraftState.MayEdit(c, t, 4), Is.False);
        Assert.That(CubeCraftState.MayEdit(c, t, 0), Is.True, "other modes pass");
        housing.Apply(new ResponseCubeHouseOwner(Acct, Other, 0, 0), Acct);
        Assert.That(CubeCraftState.MayEdit(c, t, 4), Is.True, "IsHousingOwner(plot owner)");
        housing = new HousingState();
        c.Housing = housing;
        housing.Apply(new ResponseCubeSecondOwner(Acct, Other), Acct);
        Assert.That(CubeCraftState.MayEdit(c, t, 3), Is.True, "FUN_140930d20(plot owner)");
        c.Housing = new HousingState();
        c.Massive = true;
        Assert.That(CubeCraftState.MayEdit(c, t, 3), Is.True, "FUN_1408a07b0");
    }

    [Test]
    public void MayEditPassesTheOwnPlot()
    {
        Craft(0);
        Put(Plain);
        map.TryTraits(key, out var t);
        Assert.That(CubeCraftState.MayEdit(craft.BuildContext, t, 3), Is.True);
        Assert.That(CubeCraftState.MayEdit(craft.BuildContext, t, 4), Is.True);
    }

    // ---- rotate (cubecraft_2.cpp:1062-1110)

    [Test]
    public void RotateSendsRequestCube0xeWithTheKeyAndTheNotice()
    {
        Craft(0);
        Put(Plain);
        Assert.That(craft.Rotate(false, out var send), Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(send, Is.EqualTo(new CubeRotateRequest(key, true)));
        var expect = new List<byte> { 0xe };
        expect.AddRange(BitConverter.GetBytes(key));
        expect.Add(1);
        Assert.That(Bytes(send), Is.EqualTo(expect.ToArray()));
    }

    [Test]
    public void RotateWithoutACubeIsNotice0x1a()
    {
        Craft(1);
        Assert.That(craft.Rotate(false, out var send), Is.EqualTo(CubeCraftState.EditStop.NoCube));
        Assert.That(send, Is.Null);
        Assert.That(CubeCraftState.RotateNoticeOf(CubeCraftState.EditStop.NoCube), Is.EqualTo(0x1a));
    }

    [Test]
    public void RotateOnAnotherOwnersPlotIsNotice0x1b()
    {
        Craft(2);
        Put(Plain, group: 2);
        Assert.That(craft.Rotate(false, out var send), Is.EqualTo(CubeCraftState.EditStop.NotOwner));
        Assert.That(send, Is.Null);
        Assert.That(CubeCraftState.RotateNoticeOf(CubeCraftState.EditStop.NotOwner), Is.EqualTo(0x1b));
    }

    [Test]
    public void RotateWhileTheCubeTurnsSendsNothingAndShowsNothing()
    {
        Craft(0);
        Put(Plain);
        craft.CubeTurning = k => k == key;
        Assert.That(craft.Rotate(false, out var send), Is.EqualTo(CubeCraftState.EditStop.Turning));
        Assert.That(send, Is.Null);
        Assert.That(CubeCraftState.RotateNoticeOf(CubeCraftState.EditStop.Turning), Is.Zero);
    }

    [Test]
    public void RotateNeedsALivePcInTheCubeModeAndCraftModeZeroToTwo()
    {
        Craft(0);
        Put(Plain);
        Assert.That(craft.Rotate(true, out var dead), Is.EqualTo(CubeCraftState.EditStop.NoCraft));
        Assert.That(dead, Is.Null);
        Craft(3);
        Put(Plain);
        Assert.That(craft.Rotate(false, out var mode3), Is.Not.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(mode3, Is.Null);
    }

    // ---- remove (cubecraft_2.cpp:1112-1176) and its confirm (uiugccubepalettedialog.cpp:2310-2382)

    [Test]
    public void RemoveSendsRequestCube0xcWithTheKey()
    {
        Craft(0);
        Put(Plain);
        Assert.That(craft.Remove(false, out var send), Is.EqualTo(CubeCraftState.EditStop.Send));
        var expect = new List<byte> { 0xc };
        expect.AddRange(BitConverter.GetBytes(key));
        Assert.That(Bytes(send), Is.EqualTo(expect.ToArray()));
    }

    [Test]
    public void RemoveInCraftModeTwoReturns()
    {
        Craft(2);
        Put(Plain);
        Assert.That(craft.Remove(false, out var send), Is.EqualTo(CubeCraftState.EditStop.Mode));
        Assert.That(craft.RemoveKey(false, null, out _, out var send2), Is.EqualTo(CubeCraftState.EditStop.Mode));
        Assert.That(send, Is.Null);
        Assert.That(send2, Is.Null);
        Assert.That(CubeCraftState.RemoveNoticeOf(CubeCraftState.EditStop.Mode), Is.Zero);
    }

    [Test]
    public void RemoveWithoutACubeIsNotice0x14()
    {
        Craft(0);
        Assert.That(craft.Remove(false, out var send), Is.EqualTo(CubeCraftState.EditStop.NoCube));
        Assert.That(send, Is.Null);
        Assert.That(CubeCraftState.RemoveNoticeOf(CubeCraftState.EditStop.NoCube), Is.EqualTo(0x14));
    }

    [Test]
    public void RemoveOnAnotherOwnersPlotIsNotice0x28()
    {
        Craft(1);
        Put(Plain, group: 2);
        Assert.That(craft.Remove(false, out var send), Is.EqualTo(CubeCraftState.EditStop.NotOwner));
        Assert.That(send, Is.Null);
        Assert.That(CubeCraftState.RemoveNoticeOf(CubeCraftState.EditStop.NotOwner), Is.EqualTo(0x28));
    }

    [TestCase(Bank, 0, false, 0x46f, false)]
    [TestCase(Doll, 0, false, 0x470, false)]
    [TestCase(Doll, 0, true, 0x471, false)]
    [TestCase(Password, 1, false, 0x472, false)]
    [TestCase(Trigger, 0, false, 0x473, false)]
    [TestCase(Forbid, 1, false, 0x474, true)]
    public void TheRemoveKeyAsksFirstForAnOwnFunctionCube(int item, int plotMode, bool feature, int box, bool withName)
    {
        Craft(0, plotMode: plotMode);
        Put(item);
        Assert.That(craft.RemoveKey(false, f => feature && f == CubeCraftState.FittingDollFeature, out var confirm, out var send),
            Is.EqualTo(CubeCraftState.EditStop.Confirm));
        Assert.That(confirm, Is.EqualTo(new CubeCraftState.RemoveConfirm(box, withName)));
        Assert.That(send, Is.Null);
    }

    [TestCase(Plain)]
    [TestCase(Config)]
    public void TheRemoveKeyRemovesAPlainCubeAtOnce(int item)
    {
        Craft(0);
        Put(item);
        Assert.That(craft.RemoveKey(false, null, out var confirm, out var send), Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(confirm.Text, Is.Zero);
        Assert.That(send, Is.EqualTo(new CubeRemoveRequest(key)));
    }

    [Test]
    public void PlotModeOneDropsTheDollAndTriggerBoxes()
    {
        Craft(0, plotMode: 1);
        Put(Trigger);
        Assert.That(craft.RemoveKey(false, null, out var c1, out var s1), Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That((c1.Text, s1 != null), Is.EqualTo((0, true)));
        Craft(0, plotMode: 1);
        Put(Doll);
        Assert.That(craft.RemoveKey(false, null, out var c2, out var s2), Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That((c2.Text, s2 != null), Is.EqualTo((0, true)));
        Assert.That(craft.RemoveKey(false, null, out _, out _, out long r2), Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(r2, Is.Zero, "no feature 0xd4: no doll item return");
        Craft(0, plotMode: 1);
        Put(Doll, uid: 7001);
        // FUN_140ef3840 (:2344-2350): no box, so FUN_14152f140(cube uid) and then FUN_1410abb40 the remove
        Assert.That(craft.RemoveKey(false, f => f == CubeCraftState.FittingDollFeature, out var c3, out var s3, out long r3),
            Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That((c3.Text, s3, r3), Is.EqualTo((0, new CubeRemoveRequest(key), 7001L)));
    }

    [Test]
    public void TheRemoveKeyReturnsNoDollItemsWhenItAsksOrTheCubeIsNoDoll()
    {
        Craft(0);
        Put(Doll, uid: 7001);
        Assert.That(craft.RemoveKey(false, f => f == CubeCraftState.FittingDollFeature, out var c, out _, out long r),
            Is.EqualTo(CubeCraftState.EditStop.Confirm));
        Assert.That((c.Text, r), Is.EqualTo((0x471, 0L)), "the box: the return waits for its answer");
        Craft(0, plotMode: 1);
        Put(Plain, uid: 7002);
        Assert.That(craft.RemoveKey(false, f => f == CubeCraftState.FittingDollFeature, out _, out _, out long r2),
            Is.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(r2, Is.Zero);
    }

    [Test]
    public void TheRemoveBoxAnswerHandsTheCraftCellsCubeToTheDollReturnWithTheFeature()
    {
        // UIMainPlayerInfo::OnMessage "remove" (uimainplayerinfo.cpp:552-562): any cube at GetActiveCubeCraft's cell
        Craft(0);
        Assert.That(craft.RemoveAnswerDollReturn(f => f == CubeCraftState.FittingDollFeature), Is.Zero, "no cube");
        Put(Doll, uid: 7001);
        Assert.That(craft.RemoveAnswerDollReturn(f => f == CubeCraftState.FittingDollFeature), Is.EqualTo(7001));
        Assert.That(craft.RemoveAnswerDollReturn(_ => false), Is.Zero, "feature 0xd4 off");
        Assert.That(craft.RemoveAnswerDollReturn(null), Is.Zero);
        Craft(0);
        Put(Plain, uid: 7002);
        Assert.That(craft.RemoveAnswerDollReturn(f => f == CubeCraftState.FittingDollFeature), Is.EqualTo(7002), "not only a doll");
    }

    [Test]
    public void AnotherOwnersBankAsksNothingAndIsRefused()
    {
        // FUN_140ef3840 reads the box only on a plot whose owner is the account (:2335); the remove then refuses (0x28)
        Craft(0);
        Put(Bank, group: 2);
        Assert.That(craft.RemoveKey(false, null, out var confirm, out var send), Is.EqualTo(CubeCraftState.EditStop.NotOwner));
        Assert.That(confirm.Text, Is.Zero);
        Assert.That(send, Is.Null);
    }

    // ---- home action (cubecraft_2.cpp:1241-1282)

    [Test]
    public void HomeActionSends0xdForAConfigurableCube()
    {
        Craft(0);
        Put(Config);
        Assert.That(craft.HomeAction(false, out var send), Is.EqualTo(CubeCraftState.EditStop.Send));
        var expect = new List<byte> { 0xd };
        expect.AddRange(BitConverter.GetBytes(key));
        Assert.That(Bytes(send), Is.EqualTo(expect.ToArray()));
    }

    [Test]
    public void HomeActionNeedsAConfigurableCubeAndNotCraftModeThree()
    {
        Craft(0);
        Assert.That(craft.HomeAction(false, out var none), Is.EqualTo(CubeCraftState.EditStop.NoCube));
        Put(Plain);
        Assert.That(craft.HomeAction(false, out var plain), Is.EqualTo(CubeCraftState.EditStop.NotConfigurable));
        Craft(0);
        Put(Bank);
        Assert.That(craft.HomeAction(false, out var bank), Is.EqualTo(CubeCraftState.EditStop.NotConfigurable));
        Craft(3);
        Put(Config);
        Assert.That(craft.HomeAction(false, out var mode3), Is.Not.EqualTo(CubeCraftState.EditStop.Send));
        Assert.That(new object[] { none, plain, bank, mode3 }, Is.All.Null);
    }

    // ---- attach (cubecraft_2.cpp:1284-1334)

    IOutPacket Attach(out CubeCraftState.PlacementStop stop)
    {
        stop = craft.ConfirmPlacement(false, ItemOf, out var send);
        return send;
    }

    [Test]
    public void AttachToAFreeCellSends0xbWithTheWallsSideAndAngle()
    {
        Craft(2, Attachable);
        // the reference yaw 0 starts the walk at south (4): a wall south of the cell (y - 1)
        PutAt(CubeCell.Key(cell.X, cell.Y - 1, cell.Z), Wall);
        var send = Attach(out var stop) as CubeAttachRequest;
        Assert.That(stop, Is.EqualTo(CubeCraftState.PlacementStop.Send));
        Assert.That((send.Mode, send.CellKey, send.Item.ItemId, send.Side, send.Angle),
            Is.EqualTo((CubeAttachRequest.AttachMode, key, Attachable, (byte)4, 0f)));
        var w = new ByteWriter();
        send.Write(w);
        var b = w.ToArray();
        Assert.That(b[0], Is.EqualTo(0xb));
        Assert.That(BitConverter.ToInt32(b, 1), Is.EqualTo(key));
        Assert.That(BitConverter.ToSingle(b, b.Length - 5), Is.EqualTo(0f));
        Assert.That(b[^1], Is.EqualTo(4));
    }

    [Test]
    public void AttachWithoutAWallSendsSideZero()
    {
        Craft(2, Attachable);
        var send = Attach(out var stop) as CubeAttachRequest;
        Assert.That(stop, Is.EqualTo(CubeCraftState.PlacementStop.Send));
        Assert.That((send.Side, send.Angle), Is.EqualTo(((byte)0, 0f)));
    }

    [Test]
    public void AttachTakesTheGuidesWestWall()
    {
        Craft(2, Attachable);
        owner.RotZ = 270f;
        PutAt(CubeCell.Key(cell.X - 1, cell.Y, cell.Z), Wall);
        var send = Attach(out _) as CubeAttachRequest;
        Assert.That((send.Side, send.Angle), Is.EqualTo(((byte)1, 270f)));
    }

    [Test]
    public void AttachOverAnotherItemSends0x10()
    {
        Craft(2, Attachable);
        Put(Other2, rotation: 90f);
        var send = Attach(out var stop) as CubeAttachRequest;
        Assert.That(stop, Is.EqualTo(CubeCraftState.PlacementStop.Send));
        // an attachable cube at the cell keeps its rotation's side (FUN_1410ba5f0 :4087-4090): 90 is east
        Assert.That((send.Mode, send.Side, send.Angle), Is.EqualTo((CubeAttachRequest.ReplaceMode, (byte)3, 90f)));
    }

    [Test]
    public void AttachOverTheSameItemIsTheHeldStop()
    {
        Craft(2, Attachable);
        Assert.That(map.Place(key, new CubeItemInfo { ItemId = Attachable, InstanceId = 77, Count = 1 }, _ => true), Is.True);
        Assert.That(Attach(out var stop), Is.Null);
        Assert.That(stop, Is.EqualTo(CubeCraftState.PlacementStop.SameItemHeld));
    }
}
