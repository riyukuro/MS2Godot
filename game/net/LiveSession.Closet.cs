using Godot;
using Ms2.Net.Packets;
using Ms2.Net.Wire;

namespace Ms2Godot.Net;

/// <summary>The closet's packets (UIClosetDialog::OnPacket, uiclosetdialog.cpp) and the skin items of CSceneStateGame::OnItemSkinPutOn / OnItemSkinPutOff.</summary>
public partial class LiveSession
{
    /// <summary>RecvOp::Wardrobe type 5: a closet tab came (the open closet takes it).</summary>
    public event Action<WardrobeMessage> WardrobeReceived;
    /// <summary>The item event hub's put on / off for a skin item of the own PC (the open closet marks its slot): the item's uid.</summary>
    public event Action<long> OwnSkinChanged;

    /// <summary>The tabs the server gave before the closet opened (the window reads them on open), by index.</summary>
    public readonly Dictionary<int, WardrobeTab> ClosetTabs = new();
    /// <summary>The skin items each PC wears (CSceneStateGame::OnItemSkinPutOn stores them on the PC's container), by object id then uid.</summary>
    public readonly Dictionary<int, Dictionary<long, EquipItem>> SkinItems = new();
    public int WardrobeSent;

    void OnWardrobe(WardrobeMessage m)
    {
        if (m.Tab != null) ClosetTabs[m.Tab.Index] = m.Tab;
        WardrobeReceived?.Invoke(m);
        if (LiveCheck) GD.Print($"live: wardrobe type {m.Type}{(m.Tab != null ? $" tab {m.Tab.Index} layer {m.Tab.Layer} \"{m.Tab.Name}\" {m.Tab.Slots.Count} slots" : "")}");
    }

    void OnSkinPutOn(ItemSkinPutOn o)
    {
        if (!SkinItems.TryGetValue(o.ObjectId, out var worn)) SkinItems[o.ObjectId] = worn = new();
        worn[o.Item.Uid] = o.Item;
        if (o.ObjectId == selfObject) OwnSkinChanged?.Invoke(o.Item.Uid);
        if (LiveCheck) GD.Print($"live: skin put on {o.Item.Id} uid {o.Item.Uid} slot {o.Item.Slot} by {o.ObjectId}");
    }

    void OnSkinPutOff(ItemSkinPutOff o)
    {
        if (SkinItems.TryGetValue(o.ObjectId, out var worn)) worn.Remove(o.ItemUid);
        if (o.ObjectId == selfObject) OwnSkinChanged?.Invoke(o.ItemUid);
        if (LiveCheck) GD.Print($"live: skin put off uid {o.ItemUid} by {o.ObjectId}");
    }

    /// <summary>SendOp::Wardrobe (the closet's Save, Apply, Clear, SetKey and Rename).</summary>
    public void SendWardrobe(IOutPacket packet)
    {
        WardrobeSent++;
        if (LiveCheck) GD.Print($"live: wardrobe sent {packet}");
        Send(packet);
    }

    /// <summary>The own worn items of an equipment layer (what the closet's Save stores): the equips and outfits whose item is worn in it.</summary>
    public int WornCountOfLayer(int layer)
    {
        int n = 0;
        foreach (var e in (Me.Equips ?? Array.Empty<EquipItem>()).Concat(Me.Outfit2 ?? Array.Empty<EquipItem>()))
            if ((WornLayer(e.Id) ?? 0) == layer) n++;
        return n;
    }
}
