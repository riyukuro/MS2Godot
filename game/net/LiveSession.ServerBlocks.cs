using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Launch;
using Ms2.Ui.ServerBlocks;
using Ms2.Ui.ServerWindows;
using ServerList = Ms2.Ui.Launch.ServerList;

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

    (string Host, int Port, string Name, string Address) serverNamed;

    /// <summary>The server as the player's own list names it, or its address when it is not in there; what is on the screen says so. No server
    /// can say its own name here.</summary>
    public string ServerName
    {
        get
        {
            var (host, port) = LoginAddress();
            if (host == null) return "";
            if (serverNamed.Host != host || serverNamed.Port != port)
                serverNamed = (host, port, KnownServer(host, port)?.Name, new ServerEntry("", host, port).Address);
            return serverNamed.Name is { Length: > 0 } name ? StreamerMode.WorldName(name, Settings.StreamerMode) : ShownAddress(serverNamed.Address);
        }
    }

    /// <summary>Servers that are not in the list, which the player was told about in this run.</summary>
    static readonly HashSet<(string Host, int Port)> signsSeen = new();

    /// <summary>The player was never told at a window of this server what the sign of a server means.</summary>
    public static bool ServerSignIsNew
    {
        get
        {
            var (host, port) = LoginAddress();
            return host != null && !signsSeen.Contains((host, port)) && !ServerList.Load(ServerDataFiles.ListPath).SignSeenAt(host, port);
        }
    }

    /// <summary>The player was told: kept with the saved server.</summary>
    public static void ServerSignSeen()
    {
        var (host, port) = LoginAddress();
        if (host == null || !signsSeen.Add((host, port))) return;
        var list = ServerList.Load(ServerDataFiles.ListPath);
        if (!list.Lost && list.SeeSign(host, port)) list.Save(ServerDataFiles.ListPath, out _);
    }

    /// <summary>What the player wants of each server met in this run; the list keeps it for the next one.</summary>
    static readonly Dictionary<(string Host, int Port), bool> addsShown = new();

    /// <summary>The panels and marks of the server the player is on are shown (the option page "From the server"); on no server, true.</summary>
    public static bool ServerAddsShown
    {
        get
        {
            var (host, port) = LoginAddress();
            if (host == null) return true;
            if (!addsShown.TryGetValue((host, port), out bool shown))
                addsShown[(host, port)] = shown = !ServerList.Load(ServerDataFiles.ListPath).AddsHiddenAt(host, port);
            return shown;
        }
        set
        {
            var (host, port) = LoginAddress();
            if (host == null) return;
            addsShown[(host, port)] = value;
            var list = ServerList.Load(ServerDataFiles.ListPath);
            if (!list.Lost && list.HideAdds(host, port, !value)) list.Save(ServerDataFiles.ListPath, out _);
        }
    }

    static ServerEntry KnownServer(string host, int port) => ServerList.Load(ServerDataFiles.ListPath).Entries
        .FirstOrDefault(e => e.Port == port && string.Equals(e.Host, host, StringComparison.OrdinalIgnoreCase));

    /// <summary>What servers have given, or null while none has: nothing of it exists then.</summary>
    public ServerBlockState ServerBlocks => serverBlocks;

    /// <summary>The state for a source to put its blocks in; made when the first one does.</summary>
    ServerBlockState ServerBlocksForSource() => serverBlocks ??= new ServerBlockState(ServerBlockTable.Client, ServerPresses, ServerClock)
    {
        Map = () => entry?.Field?.MapId ?? 0,
        Wishes = BlockWishes,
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
        wireBlocks.Name = ServerName;
        state.Opens(wireBlocks);
        state.Switch(wireBlocks, Settings.ServerSource);
        return state;
    }

    static ServerBlockWishes BlockWishes => new(Settings.ServerHideAll, Settings.ServerPanels, Settings.ServerMarks);

    /// <summary>A switch of the option page "From the server" changed. No server is told.</summary>
    void OnServerWishesChanged()
    {
        if (serverBlocks == null) return;
        serverBlocks.Wishes = BlockWishes;
        if (wireBlocks != null) serverBlocks.Switch(wireBlocks, Settings.ServerSource);
    }

    /// <summary>Streamer mode went on or off: the server is called by its other name.</summary>
    public void NameServerBlocks()
    {
        if (wireBlocks != null) wireBlocks.Name = ServerName;
    }

    void WarnOfServerBlocks()
    {
        if (serverBlocks.TakeTrouble() is { Length: > 0 } trouble) GD.PushWarning("live: extension server blocks does not read: " + trouble);
    }
}
