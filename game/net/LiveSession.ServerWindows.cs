using Godot;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Net;

// Server extension ServerWindows (docs/server-windows.md): the windows a server describes.
public partial class LiveSession
{
    ServerWindowState serverWindows;

    /// <summary>The windows of the connected server; empty with a server that has none.</summary>
    public ServerWindowState ServerWindows => serverWindows ??= new ServerWindowState(Send, () => GameOptions.StringLanguage, () => Time.GetTicksMsec() / 1000.0);

    /// <summary>A game connection opened: one without the extension has no windows, and one with it is greeted.</summary>
    void ServerWindowsConnected(TcpTransport g) => ServerWindows.Connected(g.Session?.Extensions ?? ExtensionSet.Empty);

    void OnServerWindows(ExtensionSet agreed, RawPacket p)
    {
        try
        {
            if (ServerWindowMessage.Accept(agreed, p) is not { } message) return;
            ServerWindows.Take(message);
            if (ServerWindows.TakeTrouble() is { Length: > 0 } trouble) GD.PushWarning("live: extension server windows: " + trouble);
            if (LogPackets) GD.Print($"live: extension server windows: {message.GetType().Name}");
        }
        catch (Exception ex) { GD.PushWarning("live: extension server windows does not read: " + ex.Message); }
    }

    /// <summary>What the player does that a server may answer with a window: a talk with an npc, and the use of an item.</summary>
    void NoteWindowCause(IOutPacket packet)
    {
        if (serverWindows == null) return;
        if (packet is ItemUseRequest) serverWindows.ItemUsed();
        else if (packet is NpcTalkBeginRequest or NpcTalkNextRequest or NpcTalkDistractorRequest) serverWindows.NpcTalked();
    }
}
