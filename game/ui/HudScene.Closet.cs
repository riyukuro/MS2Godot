using Godot;
using Ms2.Net.Packets;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIClosetDialog (0x4f76), the wardrobe of saved looks, with its C++ side as <see cref="ClosetDialogController"/>. The character
/// window's closet button toggles it (CUIService::ToggleDialog, shown with feature 0xe3); the live session feeds it the server's tabs
/// (Wardrobe) and the own item events, and it sends the closet's requests.
/// </summary>
public partial class HudScene
{
    ClosetDialogController closet;                   // from open until the close
    MovieDialog closetMovie;                         // the movie, from open until the unload

    bool ClosetOpen => closet != null && !closet.IsClosed;

    /// <summary>ToggleDialog(0x4f76): an open window closes, a closed one opens (not in the battle state: vfunc_73).</summary>
    void ToggleCloset()
    {
        if (ClosetOpen) { closet.Close(); return; }
        if (closetMovie != null) { closetMovie.Host.Unload(); closetMovie.QueueFree(); closetMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new ClosetDialogController
        {
            Notice = SystemNoticeText,
            InBattle = () => live?.SelfInBattle ?? false,
            KeyName = id => hudModel.Keys is { } k ? k.GetKeyName(k.FindKeyByActionAndPriority(id, 0)) ?? "" : "",
        };
        if (live != null)
        {
            c.Send = live.SendWardrobe;
            // UIClosetDialog::OnSave (uiclosetdialog.cpp:1000): CountItemsInLayer of the own worn items
            c.WornCount = layer => Ms2.Ui.Items.WornEquipment.CountInLayer(live.Me.ToPcInfo(live.GameSession?.ServerTime ?? 0), layer,
                hudModel.Tables.Items, hudModel.Tables.ItemModels);
            c.FindOwnedItem = uid =>
            {
                var e = live.Items.Get(uid) ?? live.Me.EquipByUid(uid);
                return e == null ? null : InventoryController.ToItem(e, hudModel.Tables.Items);
            };
            foreach (var t in live.ClosetTabs.Values.OrderBy(t => t.Index)) c.OnWardrobe(new WardrobeMessage(WardrobeMessage.TabType, t));
            Action<WardrobeMessage> onTab = c.OnWardrobe;
            Action<long> invalidate = c.InvalidateItem;
            Action<EquipItem> put = e => c.InvalidateItem(e.Uid);
            live.WardrobeReceived += onTab;
            live.OwnSkinChanged += invalidate;
            live.Me.OwnItemPutOn += put;
            live.Me.OwnItemPutOff += put;
            live.Me.OwnItemTakenOff += invalidate;
            c.Unloaded += () =>
            {
                live.WardrobeReceived -= onTab;
                live.OwnSkinChanged -= invalidate;
                live.Me.OwnItemPutOn -= put;
                live.Me.OwnItemPutOff -= put;
                live.Me.OwnItemTakenOff -= invalidate;
            };
        }
        if (!c.CanOpen(hudModel)) return;
        if (hudModel.Keys != null) hudModel.Keys.ClosetTabName = c.TabNameForKeyId;
        c.Unloaded += () =>
        {
            if (hudModel?.Keys != null && hudModel.Keys.ClosetTabName == c.TabNameForKeyId) hudModel.Keys.ClosetTabName = null;
            closetMovie?.Host.Unload(); closetMovie?.QueueFree(); closetMovie = null;
        };
        closet = c;
        closetMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        uiRoot.AddChild(closetMovie);
    }

    /// <summary>The live run's closet step: opens the closet and answers a save or a put on of the open tab; false when it
    /// did not open. The send is the real one (the request packet goes to the server).</summary>
    internal bool ClosetScripted(string action)
    {
        if (!ClosetOpen) ToggleCloset();
        if (!ClosetOpen) return false;
        switch (action)
        {
            case "save": closet.OnSave(); return true;
            case "puton": closet.OnPutOn(); return true;
            default: return true;
        }
    }
}
