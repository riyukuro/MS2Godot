using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Items;

namespace Ms2Godot.Ui;

/// <summary>
/// The item preview window: UIItemPreviewDialog (0x4ec2) as <see cref="ItemPreviewController"/>, opened by ItemPreviewMgr::OpenPreview
/// (the shop's preview and the chat item links'). STILL-OPEN: the avatar in the render target and everything listed on the controller.
/// </summary>
public partial class HudScene
{
    ItemPreviewController itemPreview;   // from open until the close
    MovieDialog itemPreviewMovie;        // the movie, from open until the unload

    bool ItemPreviewOpen => itemPreview != null && !itemPreview.IsClosed;

    /// <summary>The itemPreview guide action (guideentity_1.cpp:134), the key ItemPreviewMgr's HUD mode follows
    /// (UISceneGamePlay::vfunc_15, uiscenegame.cpp:1126-1127).</summary>
    const int ItemPreviewAction = 0x49406;
    bool itemPreviewHudOn;

    /// <summary>
    /// UISceneGamePlay::vfunc_15 (@0x141aca3b0, uiscenegame.cpp:1126-1127): ItemPreviewMgr::SetHudMode(1) while the
    /// itemPreview action is down, else SetHudMode(0). IsHudOn reads what it sets (m_bHudOn, itempreview.cpp:915).
    /// STILL-OPEN: the HUD mode's mouse cursor (ItemPreviewMgr::SetHudMode, itempreview.cpp:929-947).
    /// </summary>
    void TickItemPreviewHud() =>
        itemPreviewHudOn = hudModel?.Keys is { } keys && keys.IsActionKeyDown(ItemPreviewAction,
            dik => GodotKeyOfDik(dik) is { } key && Input.IsPhysicalKeyPressed(key));

    /// <summary>ItemPreviewMgr::IsHudOn's state, for the scripted checks.</summary>
    public bool ItemPreviewHudOnScripted => itemPreviewHudOn;
    /// <summary>Whether the preview window is up (ItemPreviewMgr::FindPreviewDialog), for the scripted checks.</summary>
    public bool ItemPreviewOpenScripted => ItemPreviewOpen;
    /// <summary>The previewed item's id (ItemPreviewMgr::GetSourceItem), 0 with no window.</summary>
    public int ItemPreviewItemIdScripted => itemPreview?.Source?.ItemId ?? 0;

    /// <summary>ItemPreviewMgr's "itemPreview" for a chat window: OpenPreview(item, 0) (uimessenger.cpp:4643-4652).</summary>
    void WireMessengerItemPreview(MessengerController c)
    {
        c.IsPreviewHudOn = () => itemPreviewHudOn;
        c.PreviewItem = item => OpenItemPreview(item, 0);
    }

    /// <summary>The same for a group chat window (uigroupmessenger.cpp:625-634).</summary>
    void WireGroupItemPreview(GroupMessengerController c)
    {
        c.IsPreviewHudOn = () => itemPreviewHudOn;
        c.PreviewItem = item => OpenItemPreview(item, 0);
    }

    /// <summary>ItemPreviewMgr::OpenPreview (@0x140d40120): the checks, then the window.</summary>
    void OpenItemPreview(Item item, int arg)
    {
        if (ItemPreviewOpen) itemPreview.Close();
        if (itemPreviewMovie != null) { itemPreviewMovie.Host.Unload(); itemPreviewMovie.QueueFree(); itemPreviewMovie = null; }
        var live = Ms2Godot.Net.LiveSession.Instance;
        var c = new ItemPreviewController { Notice = SystemNoticeText };
        if (live?.GameSession is { } gs) c.Now = () => gs.ServerTime;
        if (!c.Open(hudModel, item, arg)) return;
        c.Unloaded += () =>
        {
            itemPreviewMovie?.Host.Unload(); itemPreviewMovie?.QueueFree(); itemPreviewMovie = null;
        };
        itemPreview = c;
        itemPreviewMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"item preview: load={itemPreviewMovie.Loaded}");
        uiRoot.AddChild(itemPreviewMovie);
    }

    /// <summary>
    /// <c>--uigen-open chatitempreview</c>, through the window's own input: frame 200 puts a chat line with an item link in
    /// the log (uid 77); 210 a left click on the link, the item tooltip (TooltipManager.showTooltipTextLinkEvent's
    /// LEFT_BUTTON step, getTooltip); 225 holds the itemPreview key (Shift in the default key table), which turns
    /// ItemPreviewMgr's HUD mode on (UISceneGamePlay::vfunc_15); 240/242 a right click on the link, the RIGHT_BUTTON step:
    /// destroyTooltipByOwner, then the chat movie's own getUserData "itemPreview" (the tooltip's text only says "hold the key
    /// and right-click the item"); 270 the check, 285 the shot and the key released.
    /// </summary>
    void ChatItemPreviewShot(int frames)
    {
        if (frames == 200)
        {
            const long uid = 77; const int id = 11300001;
            ChatLog.OnItemLinks(new Ms2.Net.Packets.ChatItemLinks(new[] { new Ms2.Net.Packets.EquipItem { Uid = uid, Id = id, Rarity = 1 } }));
            ChatLog.OnUserChat(new Ms2.Net.Packets.ChatMessage(0, 0, "Me", false, 0, ChatLog.ItemLink(id, 1, uid), 0, false, 0, "", 0, 0, 0));
        }
        else if (frames == 210)
            GD.Print($"chat item preview: left click on the link at {ClickChatItemLink(MouseButton.Left)}, tooltips {TooltipLayer.Instance?.Controller.Open.Count ?? 0}");
        else if (frames == 225)
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Shift, PhysicalKeycode = Key.Shift, Location = KeyLocation.Left, Pressed = true });
        else if (frames == 240)
            GD.Print($"chat item preview: right click on the link at {ClickChatItemLink(MouseButton.Right, true)}, hud {itemPreviewHudOn}");
        else if (frames == 242)
            ClickChatItemLink(MouseButton.Right, false);
        else if (frames == 270)
            GD.Print($"chat item preview: hud {itemPreviewHudOn}, open {ItemPreviewOpen} {itemPreview?.Source?.ItemId ?? 0}, "
                + $"tooltips {TooltipLayer.Instance?.Controller.Open.Count ?? 0}");
        else if (frames == 285)
        {
            GD.Print($"chat item preview: open {ItemPreviewOpen}");
            if (shotDir != null && GetViewport().GetTexture()?.GetImage() is { } image)   // none with --headless
            {
                DirAccess.MakeDirRecursiveAbsolute(shotDir);
                image.SavePng(System.IO.Path.Combine(shotDir, "chat_item_preview.png"));
            }
            Input.ParseInputEvent(new InputEventKey { Keycode = Key.Shift, PhysicalKeycode = Key.Shift, Location = KeyLocation.Left, Pressed = false });
        }
    }

    /// <summary>
    /// A click on the drawn chars of the newest item link in the first chat window's log, given to the chat movie's player
    /// at that stage point (what <see cref="As3View"/> passes on for a window click there): both edges when
    /// <paramref name="press"/> is null, else that edge. The stage point, or (-1,-1) with no link.
    /// </summary>
    public Vector2 ClickChatItemLink(MouseButton button, bool? press = null)
    {
        if (messengers.Count == 0) return new Vector2(-1, -1);
        var h = messengers[0].Side.Host;
        if (h?.Child("m_textOutput") is not Ms2.Avm2.Flash.AsDisplayObject output
            || h.Get(output, "textField") is not Ms2.Avm2.Flash.AsTextField field) return new Vector2(-1, -1);
        int b = button == MouseButton.Right ? Ms2.Avm2.Flash.Player.RightButton : Ms2.Avm2.Flash.Player.LeftButton;
        var r = output.GetBounds(output);
        for (double y = r.Y + r.H - 1; y >= r.Y; y -= 2)
            for (double x = r.X; x < r.X + r.W; x += 2)
            {
                var (gx, gy) = output.LocalToGlobal(x, y);
                var (lx, ly) = field.GlobalToLocal(gx, gy);
                if (field.EventLinkAt(lx, ly) is not { } link || !link.StartsWith("itemTooltip", StringComparison.OrdinalIgnoreCase)) continue;
                h.Player.MouseMove(gx, gy);
                if (press != false) h.Player.MouseButton(true, b);
                if (press != true) h.Player.MouseButton(false, b);
                return new Vector2((float)gx, (float)gy);
            }
        return new Vector2(-1, -1);
    }
}
