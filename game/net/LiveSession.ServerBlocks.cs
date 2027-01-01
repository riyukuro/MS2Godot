using Godot;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;

namespace Ms2Godot.Net;

// Server extension ServerBlocks (docs/server-blocks.md): the panels, marks and words a server gives.
public partial class LiveSession
{
    ServerBlockState serverBlocks;      // none until something of a source comes
    ServerBlockSource wireBlocks;
    ServerBlockPack wireBlocksPack;     // the laid pack's, on a connection whose server offered it
    bool wireBlocksAgreed;
    PressGate serverPresses;

    static double ServerClock() => Time.GetTicksMsec() / 1000.0;

    /// <summary>The one gate for presses on everything a server draws, its windows and its blocks.</summary>
    public PressGate ServerPresses => serverPresses ??= new PressGate(GameAsks.Game);

    /// <summary>What servers have given, or null while none has: nothing of it exists then.</summary>
    public ServerBlockState ServerBlocks => serverBlocks;

    /// <summary>The state for a source to put its blocks in; made when the first one does.</summary>
    ServerBlockState ServerBlocksForSource() => serverBlocks ??= new ServerBlockState(ServerBlockTable.Client, ServerPresses, ServerClock)
    {
        Map = () => entry?.Field?.MapId ?? 0,
    };

    /// <summary>The greeting of a game connection that agreed on the blocks: the parts, places, signs and words of this client. It goes
    /// before the answer to the key, so the server knows them before it sends the player into the field.</summary>
    static IOutPacket ServerBlocksHello(ExtensionSet agreed) => agreed.Has(ServerExtension.ServerBlocks)
        ? new ServerBlockHello(OS.HasFeature("mobile"), GameOptions.StringLanguage, ServerBlockTable.Client.Names)
        : null;

    /// <summary>A game connection opened: what the one before gave goes, or stands a little while when the field stays.</summary>
    void ServerBlocksConnected(TcpTransport g, bool fieldStays)
    {
        wireBlocksAgreed = g.Session?.Extensions.Has(ServerExtension.ServerBlocks) == true;
        serverBlocks?.Connected(held: fieldStays);
        wireBlocksPack = ServerBlockPack.For(PackSet.Offered, g.ServerData?.List, ServerDataRule.Current.BlocksAnywhere);
        if (!wireBlocksAgreed && wireBlocks != null) serverBlocks.Closes(wireBlocks);
        if (!wireBlocksAgreed || wireBlocksPack?.HasWords != true) return;
        OpenWireBlocks().Take(wireBlocks, wireBlocksPack);
        WarnOfServerBlocks();
    }

    /// <summary>The server sends the player to another one: its connection is over, so nothing of it is read and no press goes out any
    /// more. What it showed goes, or stands a little while when the field stays.</summary>
    void ServerBlocksLeft(bool fieldStays)
    {
        wireBlocksAgreed = false;
        wireBlocksPack = null;
        serverBlocks?.Connected(held: fieldStays);
    }

    void OnServerBlocks(ExtensionSet agreed, RawPacket p)
    {
        if (!wireBlocksAgreed) return;
        var state = OpenWireBlocks();
        try
        {
            if (ServerBlockMessage.Accept(agreed, p) is not { } message) return;
            state.Take(wireBlocks, message);
            if (LogPackets) GD.Print($"live: extension server blocks: {message.GetType().Name}");
        }
        catch (Exception ex) { state.Refused(ex); }
        WarnOfServerBlocks();
    }

    ServerBlockState OpenWireBlocks()
    {
        var state = ServerBlocksForSource();
        wireBlocks ??= new ServerBlockSource("server", Send) { PackPanel = name => wireBlocksPack?.Panel(name) };
        state.Opens(wireBlocks);
        return state;
    }

    void WarnOfServerBlocks()
    {
        if (serverBlocks.TakeTrouble() is { Length: > 0 } trouble) GD.PushWarning("live: extension server blocks does not read: " + trouble);
    }
}
