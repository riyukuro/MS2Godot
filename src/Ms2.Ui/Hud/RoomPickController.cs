using Ms2.Avm2;
using Ms2.Formats.World;

namespace Ms2.Ui.Hud;

/// <summary>What the two pickers of dungeon rooms (UIDungeonSearchSettingDialog, UIDungeonSearchSelectDialog) share when the engine draws
/// them: a <see cref="PlainController{TModel}"/> on the base of a modal dialog.</summary>
public abstract class RoomPickController : ModalDialogController, IPlainOwner<RoomPickModel>
{
    /// <summary>What the engine's window shows; null while the movie does.</summary>
    public RoomPickModel Native { get; set; }
    public override AsObject FindEntity() => Native != null ? Native.Open(Host) : base.FindEntity();
    public override bool CoversStage => Native is { CoversStage: true } || base.CoversStage;
    public override bool EscapeKey() => !IsClosed && Native?.StepBack() == true || base.EscapeKey();
    protected override bool AlignEntity(double stageW, double stageH) => Native?.Align(Host, stageW, stageH) ?? base.AlignEntity(stageW, stageH);
    protected override void FitTo(double stageW, double stageH) => Native?.FitTo(stageW, stageH);

    public override void Layout(double stageW, double stageH)
    {
        if (Native is { } n) n.Layout(this, base.Layout, stageW, stageH);
        else base.Layout(stageW, stageH);
    }
    bool IPlainOwner<RoomPickModel>.SlotMembers(string binding, List<(string Name, object Value)> members) => false;

    /// <summary>The engine's window hears the player from now on.</summary>
    protected void Listen(IReadOnlyCollection<uint> ticked, Action ok)
    {
        Native.Model = Model;
        Native.Ticked = id => ticked.Contains(id);
        Native.TickAsked = row => Toggle(row);
        Native.OkAsked = ok;
    }

    /// <summary>The rooms as the movie's rows have them; none without a local player, whose level decides what can be entered.</summary>
    protected void ShowRooms(IReadOnlyList<DungeonRoomData> rooms, Func<uint, bool> canEnter, bool player)
    {
        var rows = new RoomPickRow[player ? rooms.Count : 0];
        for (int i = 0; i < rows.Length; i++) rows[i] = new(rooms[i].Id, DungeonRoomDialogController.RoomListText(Model.Tables, rooms[i], true), canEnter(rooms[i].Id));
        Native.SetRows(rows);
    }

    /// <summary>A click on a row's check box.</summary>
    public abstract bool Toggle(int row);
}
