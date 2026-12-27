using System.Linq;
using Godot;
using Ms2.Avm2.Flash;
using Ms2Godot.Flow;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Contracts;

namespace Ms2Godot.Tests;

/// <summary>
/// Check on a display (res://tests/character_order.tscn, with --options-file): the character list's re-order arrows and the
/// saved order. On the offline character select the selected row's down arrow is clicked, in the engine's list or in the movie (CharacterRenderer
/// onClickDownArrow -> "onClickDownArrow", the list's swapIndex, uicharacterlistdialog.cpp:2367-2405); the first two characters
/// must swap and the selection must move with the first. The dialog's server list button closes it (OnSceneLobbyServer,
/// :1432-1440), which writes its own list's order (m_1a8) to the option file's connect CharList (vfunc_4, :821-838), also
/// when the session already holds the new login's list in the server's order; a fresh list in the old order, as a new login
/// brings, must come back in the saved order (SortCharacters, :1226-1260) with the saved character selected. The file's
/// CharList is put back at the end.
/// --order-shots DIR saves pictures. Quits with 0 when all of that holds, else 1.
/// </summary>
public partial class CharacterOrderCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new CharacterOrderDriver());
        GameFlow.Start(GetTree());
    }
}

/// <summary>The check's driver, at the tree root so it outlives the scene changes.</summary>
public partial class CharacterOrderDriver : Node
{
    string shotDir;
    int failures;
    ulong[] oldList;      // the file's CharList, put back at the end

    void Fail(string what) { failures++; GD.Print("character order: FAIL " + what); }

    async System.Threading.Tasks.Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    async System.Threading.Tasks.Task<bool> Until(System.Func<bool> cond, int maxFrames)
    {
        for (int i = 0; i < maxFrames; i++) { if (cond()) return true; await Frames(1); }
        return cond();
    }
    GameFlow Flow => GetTree().Root.GetNodeOrNull<GameFlow>("GameFlow");

    void Shot(string name)
    {
        if (shotDir == null) return;
        DirAccess.MakeDirRecursiveAbsolute(shotDir);
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(shotDir, name));
    }

    static string Order() => string.Join(",", Session.List().Select(e => e.User.CharacterId));

    async System.Threading.Tasks.Task<CharacterListScene> EnterSelect()
    {
        if (!await Until(() => Flow?.Current == GameFlow.State.Login && GetTree().CurrentScene is LoginScene s && s.Controller.Host?.Entity != null, 3000)) return null;
        await Frames(30);
        UiBridge.Raise(UILoginDialogContract.Movie, UILoginDialogContract.ToHost.OnConnect);
        if (!await Until(() => GetTree().CurrentScene is CharacterListScene { ListReady: true }, 6000)) return null;
        await Frames(30);
        return (CharacterListScene)GetTree().CurrentScene;
    }

    public override async void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        for (int i = 0; i + 1 < args.Length; i++)
            if (args[i] == "--order-shots") shotDir = args[i + 1];

        if (!await Until(() => Flow?.Current == GameFlow.State.Login, 3000)) { Done("no login scene"); return; }
        oldList = GameOptions.Current.ConnectOption.CharList.ToArray();
        GameOptions.RememberCharacterOrder(System.Array.Empty<ulong>());

        var list = await EnterSelect();
        if (list == null) { Done("character select never took input"); return; }
        string before = Order();
        int sel = list.ListIndex;
        GD.Print($"character order: first entry {before}, row {sel} selected");
        Shot("01_before.png");
        var ids = before.Split(',');
        var serverOrder = Session.List().ToList();   // the order a new login brings
        if (ids.Length < 2 || sel < 0) { Done("fewer than two characters"); return; }
        // the selected row's down arrow (the up arrow on the last row), clicked where the movie draws it
        bool useDown = sel < ids.Length - 1;
        int other = useDown ? sel + 1 : sel - 1;
        if (list.Controller.Native != null)
        {
            if (list.ArrowPoint(useDown) is not { } at) { Done("the selected row shows no arrow"); return; }
            foreach (bool pressed in new[] { true, false })
            {
                Input.ParseInputEvent(new InputEventMouseMotion { Position = at, GlobalPosition = at, Relative = Vector2.One });
                await Frames(2);
                Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = pressed, Position = at, GlobalPosition = at });
                await Frames(2);
            }
        }
        else
        {
            var h = list.Controller.Host;
            var row = h.Invoke(h.Entity, "getCharacterRenderer", sel);
            if (h.Get(h.Get(row, "m_moveButton"), useDown ? "downArrow" : "upArrow") is not AsDisplayObject arrow || !arrow.IsVisible) { Done("the selected row shows no arrow"); return; }
            var b = arrow.GetBounds(null);
            var p = h.Player;
            p.MouseMove(b.X + b.W / 2, b.Y + b.H / 2); p.MouseButton(true); p.MouseButton(false);
        }
        await Frames(30);
        Shot("02_swapped.png");
        string moved = ids[sel];
        (ids[sel], ids[other]) = (ids[other], ids[sel]);
        string swapped = string.Join(",", ids);
        string after = Order();
        GD.Print($"character order: after the {(useDown ? "down" : "up")} arrow {after}, selected {Session.SelectedIndex} (list row {list.ListIndex})");
        if (after != swapped) Fail($"the arrow left the order {after}, not {swapped}");
        if (Session.List()[Session.SelectedIndex].User.CharacterId.ToString() != moved) Fail("the selection did not move with the character");
        if (list.ListIndex != other) Fail($"the list's selected row is {list.ListIndex}, not {other}");

        // back through the dialog's server list button (the movie's OnSceneLobbyServer): the dialog's close writes its order.
        // A live server list login puts its new list, in the server's order, in the session before the old scene leaves; the
        // session gets that list here as the dialog leaves
        Session.Characters = serverOrder;
        if (!list.Controller.OnCallback("OnSceneLobbyServer", System.Array.Empty<object>())) { Done("the dialog took no OnSceneLobbyServer"); return; }
        if (!await Until(() => GetTree().CurrentScene is LoginScene, 600)) { Done("no return to login"); return; }
        GameOptions.Load();
        string saved = string.Join(",", GameOptions.Current.ConnectOption.CharList);
        GD.Print($"character order: option file CharList {saved}");
        if (saved != swapped) Fail($"the option file holds CharList {saved}, not {swapped}");

        // a new login's list comes in the server's order
        Session.Characters = null;
        list = await EnterSelect();
        if (list == null) { Done("character select never took input again"); return; }
        Shot("03_relog.png");
        string again = Order();
        string shown = string.Join(",", list.Controller.Characters.Select(r => r.CharSN));
        GD.Print($"character order: after the new login {again}, dialog rows {shown}, selected row {list.ListIndex}");
        if (again != swapped) Fail($"the new login's list is {again}, not the saved {swapped}");
        if (shown != swapped) Fail($"the dialog shows {shown}, not the saved {swapped}");
        Done(null);
    }

    async void Done(string fail)
    {
        if (fail != null) Fail(fail);
        // leave character select first: its close writes the list's order (vfunc_4), then the file's own list goes back
        if (GetTree().CurrentScene is CharacterListScene)
        {
            GameFlow.ReturnToLogin();
            await Until(() => GetTree().CurrentScene is LoginScene, 600);
        }
        if (oldList != null) GameOptions.RememberCharacterOrder(oldList);
        GD.Print($"character order: {(failures == 0 ? "ok" : "FAIL")}, {failures} failures");
        GetTree().Quit(failures == 0 ? 0 : 1);
    }
}
