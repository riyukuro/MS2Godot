using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2.Ui.Touch;

namespace Ms2Godot.Ui;

/// <summary>
/// The dungeon lobby notice, UIDungeonLobby (0x4f21, movie uidungeonlobby; uidungeonlobby.cpp). The server's DungeonWaiting packet
/// (opcode 0xF0) reaches its OnRoomPacket (@0x140e17930), which stores the room and the lobby's size and opens the dialog
/// (FUN_141924680, uidialog.cpp:445); OnLoadComplete fills the title and sub title from them.
/// The game scene's leave closes it (<see cref="OnSceneLeft"/>: UISceneGame::vfunc_49 -> CloseClosableDialogs, uiservice.cpp:1496: the ctor sets flag 0,
/// not flag 2), and so does the field unload (<see cref="CloseClosableDialogs"/>).
/// STILL-OPEN: what else closes the dialog when the player leaves the lobby is not traced. A second packet while it stays open changes the values only, as in the client.
/// </summary>
public partial class HudScene
{
    DungeonLobbyController dungeonLobby;
    MovieDialog dungeonLobbyMovie;

    bool DungeonLobbyOpen => dungeonLobby != null && !dungeonLobby.IsClosed;

    /// <summary>OnRoomPacket: the members, then the open (FUN_141924680) unless the dialog is up already.</summary>
    void OnDungeonWaiting(DungeonWaiting packet)
    {
        if (DungeonLobbyOpen) { dungeonLobby.OnRoomPacket(packet); return; }
        if (!hudModel.HasLocalPlayer) return;                     // FUN_141924680: vfunc_58 and no local player
        CloseDungeonLobby();
        dungeonModel ??= NewModel(hudModel);
        var c = new DungeonLobbyController();
        c.OnRoomPacket(packet);
        var m = LobbyView.New(c);
        c.Unloaded += () =>
        {
            // the option may have put another form in its place
            if (dungeonLobby != c || dungeonLobbyMovie is not { } shown) return;
            dungeonLobbyMovie = null;
            shown.Host.Unload();
            shown.QueueFree();
        };
        dungeonLobby = c; dungeonLobbyMovie = m;
        GD.Print($"dungeon lobby: room {packet.RoomId} load={m.Loaded}");
        uiRoot.AddChild(m);
    }

    void CloseDungeonLobby()
    {
        if (DungeonLobbyOpen) dungeonLobby.Close();
        if (dungeonLobbyMovie != null)
        {
            dungeonLobbyMovie.Host.Unload(); dungeonLobbyMovie.QueueFree(); dungeonLobbyMovie = null;
        }
        dungeonLobby = null;
    }

    /// <summary>The lowest pixel a phone's title covers, 0 while there is none.</summary>
    float phoneLobbyBottom;

    /// <summary>Port extension, not in the client: a phone shows the title in letters of the notice lines' size, between the parts at the
    /// upper edge; the notice lines go below it.</summary>
    void TickPhoneLobby()
    {
        phoneLobbyBottom = 0f;
        if (dungeonLobbyMovie is not { Released: false } m || dungeonLobby?.Title is not { } title) return;
        if (PhoneWindows.Form != WindowForm.Phone)
        {
            title.SetWidth(NativeLobbyTitle.Wide);
            m.FitTo(null);
            return;
        }
        var at = dungeonLobby.PartHost.Entity;
        var (place, width, bottom) = PhoneTopPart.Of(NoticeRoomUnder(m, 1, 0f, out _), new(at.x, at.y, NativeLobbyTitle.Wide, NativeLobbyTitle.High));
        title.SetWidth(width);
        m.FitTo(place);
        phoneLobbyBottom = bottom;
    }

    /// <summary>Scripted runs: the state of the notice, for the log.</summary>
    public string DungeonLobbyText() => !DungeonLobbyOpen ? "closed" : $"open room={dungeonLobby.RoomId} size={dungeonLobby.Size} load={dungeonLobbyMovie?.Loaded}";
}
