using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Contracts;
using Ms2.Ui;

namespace Ms2Godot.Net;

public partial class LiveSession
{
    /// <summary>
    /// MS2_LIVE_RELOGIN=&lt;n&gt; (with MS2_LIVE_AUTO=1): the login and the entry with the first character (MS2_LIVE_CHAR picks
    /// another), then n times the return to the login scene the forced quit takes (HudScene's ForcedQuit:
    /// SendRequestQuitAndDisconnect and <see cref="ReturnToLoginScene"/>, windowservice.cpp:482-553) and the login and entry
    /// again. After each return the login scene must hold no game connection, no move cover, no current map and no game
    /// layer; after each entry the field must come up with its game layer and the cover down. Prints one line per step and
    /// quits 0 when every round passed, 1 at the first one that did not.
    /// </summary>
    static async Task ReloginDrive(GameFlow flow, int rounds)
    {
        var tree = flow.GetTree();
        Task Frames(int n) => LiveWait.Frames(tree, n);
        Task<bool> Until(Func<bool> c, int max) => LiveWait.Until(tree, c, max);
        void Fail(string why) { GD.PushWarning("live: relogin failed: " + why); tree.Quit(1); }
        int map0 = 0;
        for (int round = 0; round <= rounds; round++)
        {
            if (!await Until(() => tree.CurrentScene?.SceneFilePath == GameFlow.LoginScene, 6000)) { Fail($"round {round}: no login scene"); return; }
            await Frames(30);
            if (round > 0)
            {
                var s = Instance;
                bool clean = s != null && s.game == null && s.entry == null && s.remote == null && !FieldMoveCover.Up;
                GD.Print($"live: relogin {round}: login scene, game connection {(s?.game == null ? "none" : "kept")}, entry {(s?.entry == null ? "none" : "kept")}, game layer {(s?.remote == null ? "none" : "kept")}, cover {(FieldMoveCover.Up ? "up" : "down")}, map {s?.CurrentMapId}");
                if (!clean) { Fail($"round {round}: the login scene kept game state"); return; }
            }
            ulong t0 = Time.GetTicksMsec();
            if (!GameFlow.PassportStart) UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
            if (!await Until(() => flow.Current == GameFlow.State.Lobby && tree.CurrentScene?.SceneFilePath == GameFlow.LobbyScene, 1200)) { Fail($"round {round}: no character list"); return; }
            await Frames(30);
            var listed = Session.List();
            string pick = System.Environment.GetEnvironmentVariable("MS2_LIVE_CHAR");
            var first = !string.IsNullOrEmpty(pick) ? listed.FirstOrDefault(c => c.User.Name == pick) : listed.FirstOrDefault();
            if (first == null) { Fail($"round {round}: no character"); return; }
            UiBridge.Raise(UICharacterListDialogContract.Movie, UICharacterListDialogContract.ToHost.OnGameStart, first.User.CharacterId.ToString());
            bool inField = await Until(() => flow.Current == GameFlow.State.Game && tree.CurrentScene is HudScene
                && Instance is { } l && l.game != null && l.entry != null && l.remote != null && l.CurrentMapId != 0 && !FieldMoveCover.Up, 60 * 60);
            var e = Instance;
            GD.Print($"live: relogin {round}: entered map {e?.CurrentMapId} in {Time.GetTicksMsec() - t0} ms, game layer {(e?.remote == null ? "none" : "built")}, cover {(FieldMoveCover.Up ? "up" : "down")}");
            if (!inField) { Fail($"round {round}: the field did not come up"); return; }
            if (round == 0) map0 = e.CurrentMapId;
            else if (e.CurrentMapId != map0) GD.Print($"live: relogin {round}: map {e.CurrentMapId}, first entry {map0}");
            await Frames(180);
            if (round == rounds) break;
            _ = e.SendRequestQuitAndDisconnect();
            e.ReturnToLoginScene();
        }
        GD.Print($"live: relogin run done, {rounds} return(s) to the login scene and entries");
        tree.Quit(0);
    }
}
