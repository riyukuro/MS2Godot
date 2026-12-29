using System.Collections.Generic;
using System.Reflection;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2Godot.Net;

namespace Ms2Godot.Tests;

/// <summary>A session that stands in a house field without a server; whose house it is, the build mode and the helpers are the check's choice.</summary>
sealed class HouseStock
{
    public const long Own = 7001, Other = 7002;
    const int HomeField = 62000000;
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    public readonly LiveSession Session = new();

    /// <summary>The figure stands in the middle of the field without a server's word.</summary>
    sealed class Builder : ICubeCraftOwner
    {
        public bool IsLocal => true;
        public System.Numerics.Vector3 Point => default;
        public float RotZ => 0;
        public float TargetYaw => 0;
        public int StateId => 0;
        public ICubeCells Cubes => null;
    }

    public HouseStock()
    {
        Give(Session, "selfObject", 1);
        Give(Session, "accountId", Own);
        var enter = new ServerEnter { ObjectId = 1, CharacterId = 1, Channel = 1, Wallet = new long[14], UnlockedMaps = [], UnlockedTaxis = [] };
        Give(Session, "entry", new GameEntry(enter, null, new RequestFieldEnter(0, HomeField, 0, 0, 0, 0, default, default, 0)));
        Current(Session);
        Cube("Name", "Maple Cottage"); Cube("Area", 10); Cube("Height", 5);
        Session.CubeMap.SetMessage("Welcome to my house! Feel free to look around, sit down at the piano and leave a line in the book before you go home again.");
        Session.CubeMap.SetArchitectScores(3, 128);
        Session.CubeMap.SetBalance(1234567, 890);
        Give(Session.Housing, "<InHouse>k__BackingField", true);
        Owner(true);
    }

    public static void Current(LiveSession session) => typeof(LiveSession).GetProperty("Instance")!.SetValue(null, session);
    public static void Give(object of, string field, object value) => of.GetType().GetField(field, Private)!.SetValue(of, value);
    public void Cube(string name, object value) => typeof(CubeMapInfo).GetProperty(name)!.SetValue(Session.CubeMap, value);

    public void Owner(bool own)
    {
        Cube("Owner", own ? Own : Other);
        Give(Session.Housing, "<OwnerId>k__BackingField", own ? Own : Other);
    }

    public void Helpers(int count)
    {
        foreach (long id in new List<long>(Session.CubeMap.Helpers)) Session.CubeMap.RemoveHelper(id);
        for (int i = 0; i < count; i++) Session.CubeMap.AddHelper(100 + i);
    }

    public void Build(bool on) => Session.CubeCraft.Set(on ? 1 : 0, 0, null, false);

    /// <summary>The character can hold a piece.</summary>
    public void CanBuild()
    {
        if (Session.CubeCraft.Owner != null) return;
        Session.CubeCraft.Owner = new Builder();
        if (!Session.CubeCraft.ModelLoaded) Session.CubeCraft.ModelAttached();
    }

    /// <summary>So many of the piece in a row are in the stock.</summary>
    public void Stock(CubeHolder holder, int row, int count)
    {
        if (holder?.FindByIndex(row + 1) is not { } c) return;
        long uid = 9000 + row;
        Session.Furnishing.Apply(new FurnishingStorage(3, 0, c.ItemId, uid, 1, row, new EquipItem { Id = c.ItemId, Uid = uid, Rarity = 1, Amount = count }, count));
    }

    /// <summary>What the server answers to the piece that was asked for: the row the list shows as chosen.</summary>
    public void Answer(CubeHolder holder, int row)
    {
        if (Session.CubeCraft.Current?.RequestPending == true && holder?.FindByIndex(row + 1) is { } asked) Session.CubeCraft.SetCraftItem(asked.Info);
    }
}
