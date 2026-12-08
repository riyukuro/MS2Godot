using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemEventOpenBoxDialog (0x4f42) on the HUD: the field's ItemBox game event pops it up once a day when the own PC is complete
/// (OnNotifyCompleteMyPC @0x140e48020) or when the event starts while already in the field (GameEventItemBox::OnStart @0x1403caad0,
/// commonfiles/gameevent.cpp:4238-4243 -> FUN_140e48050 @0x140e48050); the EventReward packet answers it (FUN_140e47f10).
/// GameEventItemBox::vfunc_6 (@0x1403cab70, :4247-4251) only removes the event from CGameEventValueItemBox and does not close an
/// open dialog (clicking the button after removal notices s_event_open_item_box_ui_not_event_time and closes in SendEventReward).
/// </summary>
public partial class HudScene
{
    ItemEventOpenBoxController itemEventBox;
    MovieDialog itemEventBoxMovie;
    ItemEventOpenBoxWatcher itemEventBoxWatcher;
    Action unwatchItemEventBox;

    /// <summary>Whether the dialog is up (the live run's check).</summary>
    public bool ItemEventBoxOpenScripted => itemEventBox != null && !itemEventBox.IsClosed;

    /// <summary>The own PC's completion (NotifyCompleteMyPC), live ItemBox Add (GameEventItemBox::OnStart) and EventReward answer.</summary>
    void WatchItemEventBox()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        var watcher = new ItemEventOpenBoxWatcher(
            live.ItemBoxes,
            () => hudModel.HasLocalPlayer && live.SelfObjectId >= 0,
            () => live.FieldId ?? 0,
            () => live.ServerTime,
            key => live.UserValues.GetInt(0, ItemEventOpenBoxController.DayValueList, key),
            ShowItemEventBox);
        itemEventBoxWatcher = watcher;
        watcher.Attach();
        Action<Ms2.Net.Packets.EventRewardMessage> answer = m => itemEventBox?.OnEventReward(m);
        live.EventRewardReceived += answer;
        unwatchItemEventBox = () =>
        {
            watcher.Detach();
            live.EventRewardReceived -= answer;
        };
        TreeExiting += () => unwatchItemEventBox?.Invoke();
        HudOpen().Open(() => OpenItemEventBox());
    }

    /// <summary>FUN_140e48050: the field's event, the day check on the last opened day, then the dialog with its texts.</summary>
    public bool OpenItemEventBox() => itemEventBoxWatcher?.TryOpen() ?? false;

    void ShowItemEventBox(Ms2.Net.Packets.ItemBoxEvent e)
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        CloseItemEventBoxMovie();
        var strings = hudModel.Tables.GameEventStrings;
        var c = new ItemEventOpenBoxController
        {
            CurrentEvent = () => live.ItemBoxes.Get((live.FieldId ?? 0)),
            Send = live.SendEventBox,
            Throttle = Ms2.Ui.PacketThrottle.Global,
            Notice = SystemNoticeText,
        };
        c.SetEvent(e, ItemEventOpenBoxController.EventText(hudModel, strings.GetString(e.Title)),
            ItemEventOpenBoxController.EventText(hudModel, strings.GetString(e.Description)));
        c.Unloaded += CloseItemEventBoxMovie;
        itemEventBox = c;
        itemEventBoxMovie = new MovieDialog(assets, c, hudModel, ScreenMode.PixelSize(GetWindow()));
        GD.Print($"item event box: event {e.Id} box {e.BoxItemId} load={itemEventBoxMovie.Loaded}");
        uiRoot.AddChild(itemEventBoxMovie);
    }

    void CloseItemEventBoxMovie()
    {
        if (itemEventBoxMovie == null) return;
        var m = itemEventBoxMovie;
        itemEventBoxMovie = null;
        itemEventBox = null;
        m.Host.Unload();
        m.QueueFree();
    }

    /// <summary>Scripted runs: the dialog's state for the log.</summary>
    public string ItemEventBoxText() => itemEventBox == null || itemEventBox.IsClosed
        ? "closed"
        : $"open load={itemEventBoxMovie?.Loaded} name={itemEventBox.EventName} box={itemEventBox.BoxItemId} bound={itemEventBox.BoundSlot} sent={itemEventBox.Sent}";
}
