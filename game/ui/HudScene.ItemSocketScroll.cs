using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The socket unlock scroll window UIItemSocketScrollDialog (0x4f10) as <see cref="ItemSocketScrollDialogController"/>, fed by
/// the ItemSocketScroll packets. Live only: the server opens it (type 0, FUN_140f67170's OpenDialog) after the scroll's item use.
/// </summary>
public partial class HudScene
{
    ItemSocketScrollDialogController itemSocketScroll;   // from open until the close
    MovieDialog itemSocketScrollMovie;                   // the movie, from open until the unload
    Action unwatchItemSocketScroll;

    bool ItemSocketScrollOpen => itemSocketScroll != null && !itemSocketScroll.IsClosed;

    /// <summary>
    /// OnItemSocketScrollPacket (@0x140f64a20, uiitemsocketscrolldialog.cpp:190), the dialog's RecvOp 0xe3 entry: type 0
    /// (FUN_140f67170) opens the window while it is shut and the scroll is held (the scroll uid, the count and the chance set
    /// first); type 2 goes to the open window, which reads the body itself; type 3 (FUN_140f67650) always.
    /// </summary>
    void WatchItemSocketScroll()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        void On(ItemSocketScrollPacket p, Maple2.PacketLib.Tools.ByteReader r)
        {
            if (ItemSocketScrollOpen)
            {
                if (p.Type == 0) return;
                itemSocketScroll.OnPacket(p, held => ItemSocketScrollPacket.ReadUsed(r, held));
                return;
            }
            if (p.Type == 0)
            {
                if (ScrollItem(live, p.ScrollUid) == null) return;
                OpenItemSocketScroll(live, p.ScrollUid, p.Count, (int)(p.Value / 100));
            }
            else if (p.Type == 3 && ItemSocketScrollDialogController.ErrorText(hudModel.Tables, p.ErrorType, p.Code) is { } text)
                SystemNoticeText(text);
        }
        live.ItemSocketScrollReceived += On;
        unwatchItemSocketScroll = () =>
        {
            live.ItemSocketScrollReceived -= On;
            if (ItemSocketScrollOpen) itemSocketScroll.Close();
            itemSocketScroll = null;
            if (itemSocketScrollMovie != null) { itemSocketScrollMovie.Host.Unload(); itemSocketScrollMovie.QueueFree(); itemSocketScrollMovie = null; }
        };
    }

    /// <summary>CUIService::OpenDialog(0x4f10): the movie loads, and its OnLoadComplete reads the scroll's row.</summary>
    void OpenItemSocketScroll(Ms2Godot.Net.LiveSession live, long scrollUid, int count, int prob)
    {
        if (itemSocketScrollMovie != null) { itemSocketScrollMovie.Host.Unload(); itemSocketScrollMovie.QueueFree(); itemSocketScrollMovie = null; }
        var c = new ItemSocketScrollDialogController
        {
            ScrollUid = scrollUid,
            Count = count,
            Prob = prob,
            Send = live.SendItemSocketScroll,
            FindItem = uid => ScrollItem(live, uid),
            // the client edits the shared CItem; here the inventory's record is replaced and redraws
            Store = item => { if (item?.Record is { } record && live.Items.Get(item.Uid) != null) live.Items.Apply(new ItemMessage.Update(item.Uid, record)); },
            ShiftHeld = () => Input.IsKeyPressed(Key.Shift),
        };
        c.NoticeText += SystemNoticeText;
        c.Unloaded += () =>
        {
            itemSocketScrollMovie?.Host.Unload(); itemSocketScrollMovie?.QueueFree(); itemSocketScrollMovie = null;
        };
        itemSocketScroll = c;
        BindBoxAnswers();
        itemSocketScrollMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"item socket scroll: load={itemSocketScrollMovie.Loaded}");
        uiRoot.AddChild(itemSocketScrollMovie);
    }

    // ---- the scripted live run's hooks ----------------------------------------------------------------------------------

    /// <summary>The window is open with its movie loaded.</summary>
    public bool ItemSocketScrollOpenScripted() => ItemSocketScrollOpen && itemSocketScrollMovie?.Loaded == true;

    /// <summary>The bag item <paramref name="uid"/> dropped on the window's slot (FUN_140f65130).</summary>
    public bool ItemSocketScrollDropScripted(long uid)
    {
        if (!ItemSocketScrollOpenScripted()) return false;
        itemSocketScroll.Drop(uid);
        return true;
    }

    /// <summary>A movie command as the movie raises it (onClickAction, notifyslotuse).</summary>
    public bool ItemSocketScrollCallScripted(params object[] call)
    {
        if (!ItemSocketScrollOpenScripted()) return false;
        itemSocketScrollMovie.Player.External?.Invoke(itemSocketScrollMovie.Host.Id, call);
        return true;
    }

    /// <summary>The window's state for the run's log: open, the item, the count, the chance.</summary>
    public (bool Open, long Target, int Count, int Prob) ItemSocketScrollStateScripted() =>
        ItemSocketScrollOpen ? (true, itemSocketScroll.Target?.Uid ?? 0, itemSocketScroll.Count, itemSocketScroll.Prob) : default;

    /// <summary>The window closed as its close button closes it.</summary>
    public void ItemSocketScrollCloseScripted() { if (ItemSocketScrollOpen) itemSocketScroll.RequestClose(); }
}
