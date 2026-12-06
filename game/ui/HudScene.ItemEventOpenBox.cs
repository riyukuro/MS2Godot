using Godot;
using Ms2.Ui;
using Ms2.Ui.Hud;

namespace Ms2Godot.Ui;

/// <summary>
/// UIItemEventOpenBoxDialog (0x4f42) on the HUD: the field's ItemBox game event pops it up once a day when the own PC is complete
/// (FUN_140e48050 @0x140e48050), the EventReward packet answers it (FUN_140e47f10).
/// </summary>
public partial class HudScene
{
    ItemEventOpenBoxController itemEventBox;
    MovieDialog itemEventBoxMovie;
    Action unwatchItemEventBox;

    /// <summary>Whether the dialog is up (the live run's check).</summary>
    public bool ItemEventBoxOpenScripted => itemEventBox != null && !itemEventBox.IsClosed;

    /// <summary>The own PC's completion (NotifyCompleteMyPC) and the EventReward answer.</summary>
    void WatchItemEventBox()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live) return;
        Action<Ms2.Net.Packets.EventRewardMessage> answer = m => itemEventBox?.OnEventReward(m);
        live.EventRewardReceived += answer;
        unwatchItemEventBox = () => live.EventRewardReceived -= answer;
        TreeExiting += () => unwatchItemEventBox?.Invoke();
        HudOpen().Open(() => OpenItemEventBox());
    }

    /// <summary>FUN_140e48050: the field's event, the day check on the last opened day, then the dialog with its texts.</summary>
    public bool OpenItemEventBox()
    {
        if (Ms2Godot.Net.LiveSession.Instance is not { } live || !hudModel.HasLocalPlayer) return false;
        var e = live.ItemBoxes.Get((live.FieldId ?? 0));
        if (e == null || e.FieldId != (live.FieldId ?? 0)) return false;
        int today = ItemEventOpenBoxController.DayNumber(live.ServerTime);
        if (!ItemEventOpenBoxController.ShouldOpen(live.UserValues.GetInt(0, ItemEventOpenBoxController.DayValueList, e.Key), today)) return false;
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
        return true;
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
