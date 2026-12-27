using System.Collections.Generic;

namespace Ms2.Ui.Hud;

/// <summary>What the drawn dungeon room window shows (<see cref="DungeonRoomDialogController"/>) and what its parts ask for.</summary>
public sealed class RoomModel : PlainModel
{
    /// <summary>The room, as its panel works it out.</summary>
    public RoomBoard Board { get; private set; } = new();
    /// <summary>The names of the groups in the drop-down and the row of the group shown, -1 for none.</summary>
    public IReadOnlyList<string> Groups { get; private set; } = Array.Empty<string>();
    public int Group { get; private set; } = -1;
    /// <summary>The rooms of the group and the row of the room shown, -1 for none.</summary>
    public IReadOnlyList<string> Rooms { get; private set; } = Array.Empty<string>();
    public int Room { get; private set; } = -1;
    /// <summary>Counts the lists shown: a new list begins at its first row, or where the room shown is.</summary>
    public int List { get; private set; }
    /// <summary>What is out at the server and not answered yet.</summary>
    public RoomAsk Asked { get; private set; }

    public Action<int> AskGroup = static _ => { }, AskRoom = static _ => { }, Fold = static _ => { };
    public Action Solo = static () => { }, Party = static () => { }, Search = static () => { }, Reset = static () => { },
        Favourite = static () => { }, FindHelper = static () => { }, FindMember = static () => { }, Expert = static () => { },
        Extra = static () => { }, Condition = static () => { };

    /// <summary>The words the dialog tells about one of its named parts (null: none now); the desktop shows them beside the pointer.</summary>
    public Func<string, string> Words = static _ => null;

    public void SetBoard(RoomBoard board) => Board = board;
    public void SetGroups(IReadOnlyList<string> labels) { Groups = labels; Changed(PlainDirty.Content); }
    public void SetGroup(int row) { if (Group != row) { Group = row; Changed(PlainDirty.Content); } }
    public void SetRooms(IReadOnlyList<string> labels, int chosen)
    {
        (Rooms, Room) = (labels, chosen);
        List++;
        Changed(PlainDirty.Rows | PlainDirty.Content);
    }
    public void SetRoom(int row) { if (Room != row) { Room = row; Changed(PlainDirty.Rows); } }
    public void SetAsked(RoomAsk asked) { Asked = asked; Changed(PlainDirty.Values); }
}
