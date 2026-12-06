using System;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemBillBoardDialog (0x4f4f, <see cref="ItemBillboardDialogController"/>): the install form the item function InstallBillBoard opens
/// (@0x140d20690) and the card of an installed billboard the server's PlayerHost mode 6 opens. Its ctor registers the packet handler for the
/// life of the object, so <see cref="WatchItemBillboard"/> subscribes once while the HUD lives. Live only.
/// STILL-OPEN: CanInstallBillboard's cube map, interact object, portal and npc distance tests (the port holds no field cube map): only the
/// tests on what the HUD has run here; the server answers a refused place with the mode 7 failure notice.
/// </summary>
public partial class HudScene
{
    ItemBillboardDialogController itemBillboard;     // from open until the close
    MovieDialog itemBillboardMovie;                  // the movie, from open until the unload
    bool itemBillboardWatched;
    Action unwatchItemBillboard;

    bool ItemBillboardOpen => itemBillboard != null && !itemBillboard.IsClosed;

    void WatchItemBillboard()
    {
        if (itemBillboardWatched || Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        itemBillboardWatched = true;
        Action<ItemBillboardMessage> got = OnItemBillboardPacket;
        live.ItemBillboardReceived += got;
        unwatchItemBillboard = () => { live.ItemBillboardReceived -= got; itemBillboardWatched = false; };
    }

    ItemBillboardDialogController MakeItemBillboard(Ms2Godot.Net.LiveSession live)
    {
        var tables = hudModel.Tables;
        var c = new ItemBillboardDialogController
        {
            Tables = tables,
            Send = live.SendItemBillboard,
            Banner = SystemNoticeText,
            Notice = SystemNoticeText,
            GmLevel = () => ChatLog?.GmLevel() ?? 0,
            FindItem = uid => inventory?.FindItem(uid),                                 // g_143ab2a90.FindItemByUid
            RequestUse = (item, arg) => inventory?.FunctionUse(item, arg) ?? false,    // FUN_140a63880
            ProfilePath = (id, name) => Ms2Godot.Net.ProfileImageService.Images.Path(id, name, true),
            LocalTime = t => Ms2.Net.MsTime.LocalTm(t),
            OpenHome = id => GD.Print($"item billboard: home of {id} is not ported (FUN_1418fd6c0, STILL-OPEN)"),
            CanInstall = () => hudModel.HasLocalPlayer,
        };
        c.Unloaded += () => { itemBillboardMovie?.Host.Unload(); itemBillboardMovie?.QueueFree(); itemBillboardMovie = null; };
        return c;
    }

    void LoadItemBillboard(ItemBillboardDialogController c)
    {
        if (itemBillboardMovie != null) { itemBillboardMovie.Host.Unload(); itemBillboardMovie.QueueFree(); itemBillboardMovie = null; }
        itemBillboard = c;
        itemBillboardMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"item billboard: install={c.Installing} load={itemBillboardMovie.Loaded}");
        uiRoot.AddChild(itemBillboardMovie);
    }

    /// <summary>InstallBillBoard (@0x140d20690): the dialog's CanInstallBillboard, then the install form of the item.</summary>
    void OpenItemBillboardInstall(Item item)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) { GD.Print("item billboard: needs the live session"); return; }
        var c = ItemBillboardOpen ? itemBillboard : MakeItemBillboard(live);
        if (!c.CanInstall()) return;
        if (!c.OpenInstall(item.Uid)) return;
        LoadItemBillboard(c);
    }

    /// <summary>OnBillboardPacket (@0x140c32020).</summary>
    void OnItemBillboardPacket(ItemBillboardMessage m)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var c = ItemBillboardOpen ? itemBillboard : MakeItemBillboard(live);
        if (c.OnPacket(m)) LoadItemBillboard(c);
    }

    // the live run's steps
    internal bool ItemBillboardIsOpen => ItemBillboardOpen;
    internal string ItemBillboardState => itemBillboard == null ? "none" : $"loaded={itemBillboardMovie?.Loaded} install={itemBillboard.Installing} title={itemBillboard.Info.Title} closed={itemBillboard.IsClosed}";
    internal void ItemBillboardCloseScripted() { if (ItemBillboardOpen) itemBillboard.Close(); }
}
