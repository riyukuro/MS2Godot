using System;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using Godot;
using Ms2.Formats.Options;
using Ms2.Formats.Pack;
using Ms2.Net;
using Ms2.Net.Packets;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using ServerList = Ms2.Ui.Launch.ServerList;
using Ms2.Ui.Launch;

namespace Ms2Godot.Net;

/// <summary>A server's own data around the login (docs/server-data.md, "The question"): the question before anything is typed, the login
/// held up when the server wants another pack than this run has, and the same after a change during play.</summary>
public partial class LiveSession
{
    /// <summary>The last login sent nothing, as the server's data was asked about and the player went back, or the game starts again.</summary>
    public bool LastDataHeld { get; private set; }

    /// <summary>The login server has said whether it brings data of its own, or this address needs no question.</summary>
    public static bool DataKnown => LoginAddress() is { Host: not null } at && RegisterOffers.HasData(at.Host, at.Port) != null;

    static string dataPassed;       // the optional pack this run plays without although the player has not refused it

    static ServerDataState DataState(string host, int port) =>
        new(ServerDataRule.Current, ServerList.Load(ServerDataFiles.ListPath).DataOf(host, port), RunFiles.Asked, dataPassed);

    /// <summary>A login, and again after each question that ends without a pack. Every round needs the player's press.</summary>
    async Task<T> WithDataAsync<T>(Func<Task<T>> login)
    {
        while (true)
        {
            var (at, port) = LoginAddress();
            var state = DataState(at, port);
            ServerDataRule.Current = ServerDataRule.Current with { GoesOn = o => state.GoesOn(o) };
            try { return await login(); }
            catch (ServerDataHeldException e)
            {
                Ms2.Ui.SessionBoxes.CloseWaitingTicket();
                GD.Print("live: login held: " + e.Message);
                // the way back after a restart asks over the login screen: its window is open where the question would be
                if (returning != null) { returning.Data = e; throw; }
                // a login is the player's own act and goes on by itself, but not the one a launcher's ticket starts in every run
                bool asked = GameFlow.PassportStart && RunFiles.Asked;
                if (!IsInsideTree() || await AskDataAsync(this, e.Offer, e.Host, e.Connected, asked) != ServerDataEnd.Without) throw;
            }
        }
    }

    /// <summary>
    /// Before the login, when the player has picked the server and nothing is typed yet: its offer, and the question when this run is
    /// not with that pack. One short connection, and only to a server whose hello says that it has data (<see cref="RegisterOffers"/>).
    /// </summary>
    /// <param name="wanted">The login screen still waits: no login has begun and it is there.</param>
    public static async Task AskDataEarlyAsync(Node scene, Func<bool> wanted)
    {
        var args = LaunchArgs();
        if (args.Problem != null || ServerDataLayer.IsOpen || RestartBoxLayer.IsOpen) return;
        var (at, port) = LoginAddress(args);
        if (string.IsNullOrEmpty(at) || port <= 0 || RegisterOffers.HasData(at, port) is not { } has) return;
        var rule = ServerDataRule.Current;
        if (rule.Own || !has && rule.Laid == null) return;
        ServerDataWord word;
        if (has)
        {
            ServerDialects.Current = ServerDialects.Select(at, args.Dialect);
            word = await ServerDataClient.AskAsync(at, port);
            if (word == null) return;       // the login itself hears the offer again
        }
        else word = new ServerDataWord(null, at, null);
        if (!GodotObject.IsInstanceValid(scene) || !scene.IsInsideTree() || ServerDataLayer.IsOpen || RestartBoxLayer.IsOpen || !wanted()) return;
        if (!DataState(at, port).Opens(word.Offer)) return;
        await AskDataAsync(scene, word.Offer, word.Host, word.Connected, RunFiles.Asked);
    }

    /// <summary>The server took another pack while the player was in the game: the login scene, and the question over it. One press loads the
    /// change and goes back in.</summary>
    void LoginSceneForData(ServerDataHeldException e)
    {
        ReturnToLoginScene();
        AskDataAgain(this, e);
    }

    /// <summary>The question after the way back to the login scene. It never goes on by itself: the player has just been taken out of the
    /// game and is to see why.</summary>
    public static async void AskDataAgain(Node any, ServerDataHeldException e)
    {
        try { await AskDataAsync(any, e.Offer, e.Host, e.Connected, true); }
        catch (Exception x) { GD.PushWarning("live: no question about the server's data: " + x.GetType().Name); }
    }

    static Task<ServerDataEnd> AskDataAsync(Node any, ServerDataOffer offer, string at, IPAddress connected, bool asked)
    {
        var tree = any.GetTree();
        var (host, port) = LoginAddress();
        var list = ServerList.Load(ServerDataFiles.ListPath);
        var known = list.Entries.FirstOrDefault(e => e.Port == port && string.Equals(e.Host, host, StringComparison.OrdinalIgnoreCase));
        var entry = known ?? new ServerEntry("", host, port);
        if (known == null) entry = entry with { Name = entry.Address };
        ServerEntry With(string pack) => entry with { Data = pack == null ? null : new KeptPack(pack) };
        var ended = new TaskCompletionSource<ServerDataEnd>(TaskCreationOptions.RunContinuationsAsynchronously);
        string dataDir = Settings.DataDir;
        var dialect = LaunchArgs().Dialect;
        var form = new ServerDataForm(offer, list.DataOf(host, port), ServerDataRule.Current)
        {
            Text = key => LaunchText.Of(key, Ui.UiAssets.OwnText),
            Server = known != null ? StreamerMode.WorldName(known.Name, Settings.StreamerMode) : ShownAddress(entry.Address),
            Asked = asked,
            Download = o => new PackDownload(ServerDataFiles.Store, o, ServerDataPlace.Of(o.Address, at, connected)),
            Again = async stop =>
            {
                ServerDialects.Current = ServerDialects.Select(host, dialect);
                var word = await ServerDataClient.AskAsync(host, port, stop);
                if (word != null) (at, connected) = (word.Host, word.Connected);
                return word;
            },
            Fits = pack => { using var plain = new PackSet(dataDir); return pack.Fits(plain); },
            NifXml = () => Settings.NifXml,
            Metered = AndroidFiles.Metered,
            Keep = pack => KeepData(host, port, pack),
            Restart = pack => RunFiles.Restart(tree, With(pack), RunFiles.Folder, asked: true),
            EndFor = pack => RunFiles.End(tree, With(pack), RunFiles.Folder, asked: true),
            Log = line => GD.Print("server data: " + line),
        };
        form.Ended = (end, passed) =>
        {
            if (passed) dataPassed = form.Offer?.List;
            GD.Print("server data: question over: " + end);
            ended.TrySetResult(end);
        };
        ServerDataLayer.Show(any, form);
        form.Start();
        return ended.Task;
    }

    static bool KeepData(string host, int port, KeptPack pack)
    {
        var list = ServerList.Load(ServerDataFiles.ListPath);
        if (list.Lost) return false;
        return !list.KeepData(host, port, pack) || list.Save(ServerDataFiles.ListPath, out _);
    }
}
