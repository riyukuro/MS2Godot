using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2.Net.Wire;
using Ms2.Ui.Launch;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using ServerList = Ms2.Net.Packets.ServerList;

namespace Ms2Godot.Net;

/// <summary>A restart the server announced (docs/planned-restarts.md): the count while the player is in the game, the wait over the login
/// screen once the connection is gone, and the login with the server's note after it. Without the extension nothing of it happens.</summary>
public partial class LiveSession
{
    RestartCount restart;

    /// <summary>The announced restart; empty with a server that has none.</summary>
    public RestartCount Restart => restart ??= new RestartCount { Ask = r => Send(r) };

    /// <summary>A way back after a restart that is under way: what it shows instead of a password, and the player's word to stop.</summary>
    sealed class Return(ReturnNote note, string user, CancellationToken stop)
    {
        public ReturnNote Note { get; } = note;
        public string User { get; } = user;
        public CancellationToken Stop { get; } = stop;
        /// <summary>Why the login server did not take the note; null when it was not about that.</summary>
        public ReturnStop? Why { get; set; }
        /// <summary>The server came back with other data than this run has: asked once the wait's window is gone.</summary>
        public ServerDataHeldException Data { get; set; }
    }

    /// <summary>Set only while the two logins of a return run.</summary>
    Return returning;

    /// <summary>A game connection opened: a server without the extension has no plan, and one with it tells it anew.</summary>
    void RestartConnected(TcpTransport g)
    {
        if (g.Session?.Extensions.Has(ServerExtension.ServerRestart) != true) restart?.Clear();
    }

    void OnServerRestart(ExtensionSet agreed, RawPacket p)
    {
        RestartMessage said;
        try { said = RestartMessage.Accept(agreed, p); }
        catch (Exception ex) { GD.PushWarning("live: extension restart does not read: " + ex.Message); return; }
        if (said == null) return;
        if (LogPackets) GD.Print($"live: extension restart: {said.GetType().Name}");
        Restart.Take(said);
        if (said is not RestartDown) return;
        // the server closes the connection after this: the player goes before, and not in the middle of this packet
        int gen = gameGeneration;
        Callable.From(() =>
        {
            if (exitCts.IsCancellationRequested || gen != gameGeneration || ShutdownNotices.Closing) return;
            _ = SendRequestQuitAndDisconnect();
            WaitForRestart();
        }).CallDeferred();
    }

    /// <summary>
    /// The game connection is gone. When an announced restart is why, this leaves for the login screen and waits there for the server.
    /// </summary>
    /// <returns>False: no restart; the caller says what it always says.</returns>
    bool WaitForRestart()
    {
        if (restart is not { Near: true } || ShutdownNotices.Closing) return false;
        // all of it is the session's, which the way to the login screen empties
        var (backAt, spread, reason) = (restart.BackAt, restart.SpreadSeconds, restart.Reason);
        var note = restart.TakeNote();
        var back = new ReturnPlace(keptUser ?? "", pickedServer, CurrentChannel, entry?.Enter?.CharacterId ?? chosen?.User.CharacterId ?? 0);
        string name = ServerNameShown();
        GD.Print($"live: the server restarts; waiting for it ({(note is { Ready: true } ? "with" : "without")} a note)");
        ReturnToLoginScene();
        Return last = null;
        var wait = new RestartWait(note, backAt, spread)
        {
            Text = key => LaunchText.Of(key, UiAssets.OwnText),
            Server = name, Reason = reason,
            LookAt = LookForServerAsync,
            Enter = (n, stop) => ReturnAsync(last = new Return(n, back.User, stop), back),
        };
        wait.Ended += how =>
        {
            GD.Print("live: the wait for the server ended: " + how);
            if (how != RestartEnd.Login) return;
            // once this window is gone
            if (last?.Data is { } held) Callable.From(() => AskDataAgain(this, held)).CallDeferred();
            else if (!Busy && LastLoginRefusal == null && !LastVersionMismatch) Callable.From(TicketConnects).CallDeferred();
        };
        ServerDataLayer.Show(this, wait);
        wait.Start();
        return true;
    }

    /// <summary>A launcher's login screen has no dialog: it connects by itself, which it did not do under the window.</summary>
    void TicketConnects()
    {
        if (GameFlow.PassportStart && IsInsideTree() && GetTree().CurrentScene is LoginScene scene) scene.PassportConnect();
    }

    /// <summary>Where the player was.</summary>
    readonly record struct ReturnPlace(string User, string World, int Channel, long CharacterId);

    /// <summary>The server as the player's own list calls it, else its address as far as it may be shown.</summary>
    static string ServerNameShown()
    {
        var (host, port) = LoginAddress();
        var known = Ms2.Ui.Launch.ServerList.Load(ServerDataFiles.ListPath).Entries
            .FirstOrDefault(e => e.Port == port && string.Equals(e.Host, host, StringComparison.OrdinalIgnoreCase));
        return known != null ? StreamerMode.WorldName(known.Name, Settings.StreamerMode) : ShownAddress(new ServerEntry("", host ?? "", port).Address);
    }

    /// <summary>One look at the login server: whether it takes the note now. A server that is not there, or is another version in the
    /// middle of an update, is not back yet.</summary>
    static async Task<RestartLook> LookForServerAsync(ReturnNote note, CancellationToken stop)
    {
        try
        {
            var args = LaunchArgs();
            var (host, port) = LoginAddress();
            if (string.IsNullOrEmpty(host) || port <= 0) return RestartLook.NotYet;
            ServerDialects.Current = ServerDialects.Select(host, args.Dialect);
            using var t = new TcpTransport();
            var why = await new LoginClient(t) { Return = note }.AskReturnAsync(host, port, stop);
            return RestartWait.Seen(why, note.Ready);
        }
        catch (Exception ex)
        {
            if (LogPackets) GD.Print("live: the server is not back yet: " + ex.GetType().Name);
            return RestartLook.NotYet;
        }
    }

    /// <summary>The login with the note and the way into the game, as far as it gets. Every end that the login screen explains itself is
    /// <see cref="RestartTry.Told"/>.</summary>
    async Task<RestartTry> ReturnAsync(Return way, ReturnPlace to)
    {
        var stop = way.Stop;
        try
        {
            if (Busy) return RestartTry.Later;
            returning = way;
            bool inside;
            try { inside = await LoginAgainAsync(to); }
            finally { returning = null; }
            if (stop.IsCancellationRequested)
            {
                // the player left the wait while the login was on its way: it is not wanted any more
                if (inside) { await SendRequestQuitAndDisconnect(); ResetSessionCaches(); }
                TicketConnects();
                return RestartTry.Told;
            }
            if (inside) return await GameFlow.ReturnInto(this, to.CharacterId) ? RestartTry.In : RestartTry.Told;
            var how = RestartTries.Of(way.Why, LastLoginRefusal?.State, LastVersionMismatch || LastDataHeld || LastWaitingTicketCancelled);
            if (how == RestartTry.Told && LastLoginRefusal is { } refused)
            {
                MessageBoxLayer.Ensure(this);
                FrontEndBoxes.LoginRefused(refused);
            }
            return how;
        }
        catch (Exception ex)
        {
            GD.PushWarning("live: the return after the restart failed: " + ex.Message);
            return RestartTry.Told;
        }
    }

    /// <summary>Both logins: to the server the player was on, and to the channel of then when it is open again.</summary>
    async Task<bool> LoginAgainAsync(ReturnPlace to)
    {
        ServerList list = await FetchServerListAsync(to.User, "");
        if (list == null) return false;
        var (choice, problem) = Ms2.Ui.ServerListPick.PickPinned(list, to.World, to.Channel, TestHooks.Env(Hook.LIVE_CHANNEL));
        if (problem != null) GD.PushWarning(problem);
        if (choice == null || choice.Server.Addresses.Length == 0) return false;
        int channel = choice.Server.Name == to.World && choice.Channels.Contains((ushort)to.Channel) ? to.Channel : choice.Channel;
        var (host, port) = choice.Server.Addresses[Random.Shared.Next(choice.Server.Addresses.Length)];
        return await ConnectServerAsync(list, choice.Server.Name, choice.ServerId, channel, host, port);
    }
}
