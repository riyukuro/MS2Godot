using System.Linq;
using System.Reflection;
using Godot;
using Ms2Godot.Ui;

namespace Ms2Godot.Tests;

/// <summary>
/// Headless check (res://tests/chapter_book_keys.tscn, with game data): the chapter book page (UIChapterBook 0x4f37) holds the own
/// pc's move and attack keys while it is up (vfunc_2 @0x140e0a7d0 -> FUN_141901470(0, 0x4f37), uichapterbook.cpp:195; the pc's state
/// flag 0x20 and CKeyTable::SetMode(0), uicommon.cpp:1540-1682) and gives them back when it hides (onHide, vfunc_3 @0x140e0a800).
/// It drives real key events through the window's input path (Input.ParseInputEvent), as <see cref="ModalKeysDriver"/> does: the own
/// player walks on a held Up until it has covered WalkGoal on the ground; with the book open the held Up moves nothing and reads no
/// direction; after the page closes a key that was released while it was up does not carry on, and a held Up walks again. Then the
/// book and a cut scene (layer 0x4e58, the cinematic's own take) overlap in both orders: the move channel stays held until the last
/// of the two lets go, and the book's close does not give the cut scene's hold away. A book whose movie fails to load (its entity is
/// not found) takes no hold and lets the reward notify's toasts through; when it replaces a book that is up, that page's hold goes back too. A popup menu
/// (UIPopUpMenu 0x4e39) that is open when the pc dies is closed by the death's ClosePopupMenu (mypc.cpp:1354), which gives its move hold back. Quits with 0 when all of that
/// holds, else 1.
/// </summary>
public partial class ChapterBookKeysCheck : Node
{
    public override void _Ready()
    {
        GetTree().Root.Size = new Vector2I(1280, 720);   // a headless window is 64x64; the HUD needs its real layout
        GetTree().Root.CallDeferred(Node.MethodName.AddChild, new ChapterBookKeysDriver());
        GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://ui/hud.tscn");
    }
}

/// <summary>A page whose movie loads but whose entity is not found: the load fails (UiHost.Load), as a broken movie does.</summary>
public sealed class NoEntityChapterBook : Ms2.Ui.Hud.ChapterBookController
{
    public override Ms2.Avm2.AsObject FindEntity() => null;
}

/// <summary>The check's driver, at the tree root so it outlives the scene change to the HUD.</summary>
public partial class ChapterBookKeysDriver : Node
{
    const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    const int CutSceneLayer = 0x4e58;
    /// <summary>The ground distance a held Up walks in the baseline and after the close (see <see cref="ModalKeysDriver"/>).</summary>
    const float WalkGoal = 40f;
    const int WalkFrames = 600;
    HudScene hud;
    Player me;
    Vector3 start;
    int stage, wait, bookId;
    readonly ulong startMs = Time.GetTicksMsec();
    string note = "";
    bool notHeld;

    static void Key_(Key key, bool pressed) =>
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });

    static Ms2.Ui.KeyInputLayers Keys => Ms2.Ui.KeyInput.Shared;

    void Finish(bool ok, string what)
    {
        Key_(Key.Up, false);
        GD.Print("chapter book keys: " + (ok ? "OK " : "FAIL ") + what);
        GetTree().Quit(ok ? 0 : 1);
        SetProcess(false);
    }

    Ms2.Ui.PlayerState hudModel_Player() =>
        ((Ms2.Ui.UiModel)hud.GetType().GetField("hudModel", Private).GetValue(hud)).Player;

    float Walked() { var d = me.GlobalPosition - start; return new Vector2(d.X, d.Z).Length(); }
    float Moved() => (me.GlobalPosition - start).Length();
    bool BookUp() => hud.ChapterBookUp;
    void OpenBook() => hud.GetType().GetMethod("ShowChapterBook", Private, null, new[] { typeof(int), typeof(bool) }, null).Invoke(hud, new object[] { bookId, false });
    /// <summary>The page's own hide: the movie's onHide call, which the controller answers with Hide and Hidden (the unload).</summary>
    void CloseBook()
    {
        var c = (Ms2.Ui.Hud.ChapterBookController)hud.GetType().GetField("chapterBook", Private).GetValue(hud);
        c.OnCallback("onHide", System.Array.Empty<object>());
    }

    public override void _Process(double delta)
    {
        if (Time.GetTicksMsec() - startMs > 300_000) { Finish(false, $"timed out at stage {stage}"); return; }
        switch (stage)
        {
            case 0:                         // the HUD is up: the baseline, Up held walks the player
            {
                if (GetTree().CurrentScene is not HudScene h || !Field.LoadComplete) return;
                if (GetTree().GetFirstNodeInGroup(Player.Group) is not Player p) return;
                if (++wait < 60) return;
                hud = h; me = p; wait = 0;
                var model = (Ms2.Ui.UiModel)hud.GetType().GetField("hudModel", Private).GetValue(hud);
                bookId = model.Tables.ChapterBooks.Books.Select(b => b.Id).DefaultIfEmpty(0).Min();
                if (bookId == 0) { Finish(false, "no chapter book row in the data"); return; }
                start = me.GlobalPosition;
                Key_(Key.Up, true);
                stage = 1;
                return;
            }
            case 1:
            {
                if (Walked() < WalkGoal && ++wait < WalkFrames) return;
                Key_(Key.Up, false);
                if (Walked() < WalkGoal) { Finish(false, $"baseline: held Up walked the player {Walked():F2} of {WalkGoal} in {wait} frames, the check has no walk to compare"); return; }
                note = $"baseline Up walked {Walked():F1}";
                wait = 0; stage = 2;
                return;
            }
            case 2:                         // settle, then open the book
            {
                if (++wait < 30) return;
                OpenBook();
                wait = 0; stage = 3;
                return;
            }
            case 3:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, note + "; the book did not open"); return; }
                if (++wait < 30) return;
                notHeld = !Keys.MoveHeld;        // not final here: the run goes on to measure what the held key does
                start = me.GlobalPosition;
                Key_(Key.Up, true);
                wait = 0; stage = 4;
                return;
            }
            case 4:
            {
                if (++wait < 40) return;
                var move = Movement.MoveInput.Read();
                string held = $"book up, held Up: moved {Moved():F2}, read move {move.Move}";
                if (notHeld) held += " (the move channel is not held)";
                if (notHeld || Moved() > 0.05f || move.Move != Vector2.Zero) { Finish(false, note + "; " + held); return; }
                note += "; " + held;
                Key_(Key.Up, false);                // released while the book is up: nothing may carry on after the close
                wait = 0; stage = 5;
                return;
            }
            case 5:
            {
                if (++wait < 10) return;
                CloseBook();
                wait = 0; stage = 6;
                return;
            }
            case 6:
            {
                if (++wait < 40) return;
                if (Keys.MoveHeld) { Finish(false, note + "; the book closed and the move channel is still held"); return; }
                var move = Movement.MoveInput.Read();
                if (Moved() > 0.05f || move.Move != Vector2.Zero) { Finish(false, note + $"; after the close with Up released: moved {Moved():F2}, read move {move.Move}"); return; }
                start = me.GlobalPosition;
                Key_(Key.Up, true);
                wait = 0; stage = 7;
                return;
            }
            case 7:
            {
                if (Walked() < WalkGoal && ++wait < WalkFrames) return;
                Key_(Key.Up, false);
                if (Walked() < WalkGoal) { Finish(false, note + $"; closed, Up walked {Walked():F1} of {WalkGoal} in {wait} frames"); return; }
                note += $"; closed, Up walked {Walked():F1}";
                // overlap, the book first: the cut scene takes its layer while the book is up; the book's close leaves it held
                OpenBook();
                wait = 0; stage = 8;
                return;
            }
            case 8:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, note + "; the book did not open again"); return; }
                Keys.Channels(false, Ms2.Ui.KeyLayerHold.Move, CutSceneLayer);
                CloseBook();
                wait = 0; stage = 9;
                return;
            }
            case 9:
            {
                if (++wait < 10) return;
                if (!Keys.MoveHeld) { Finish(false, note + "; book first: the book's close gave the cut scene's hold away"); return; }
                Keys.Channels(true, Ms2.Ui.KeyLayerHold.Move, CutSceneLayer);
                if (Keys.MoveHeld) { Finish(false, note + "; book first: the move channel is held after both let go"); return; }
                note += "; book then cut scene: held until the cut scene ended";
                // the cut scene first: the book opens and closes inside it; the cut scene's end then gives the keys back
                Keys.Channels(false, Ms2.Ui.KeyLayerHold.Move, CutSceneLayer);
                OpenBook();
                wait = 0; stage = 10;
                return;
            }
            case 10:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, note + "; the book did not open in the cut scene"); return; }
                CloseBook();
                wait = 0; stage = 11;
                return;
            }
            default:
            {
                if (++wait < 10) return;
                if (!Keys.MoveHeld) { Finish(false, note + "; cut scene first: the book's close gave the cut scene's hold away"); return; }
                Keys.Channels(true, Ms2.Ui.KeyLayerHold.Move, CutSceneLayer);
                bool free = !Keys.MoveHeld;
                note += $"; cut scene then book: held through the book's close, {(free ? "free" : "still held")} after the cut scene";
                if (!free) { Finish(false, note); return; }
                // a book whose movie does not load: no hold, no page, the toasts are not left blocked
                hud.GetType().GetMethod("ShowChapterBook", Private, null, new[] { typeof(int), typeof(bool), typeof(Ms2.Ui.Hud.ChapterBookController) }, null)
                    .Invoke(hud, new object[] { bookId, false, new NoEntityChapterBook() });
                wait = 0; stage = 12;
                return;
            }
            case 12:
            {
                if (++wait < 5) return;
                var rn = (Ms2.Ui.Hud.RewardNotifyController)hud.GetType().GetMethod("EnsureRewardNotify", Private).Invoke(hud, null);
                var page = hud.GetType().GetField("chapterBook", Private).GetValue(hud);
                if (Keys.MoveHeld || Keys.AttackHeld || BookUp() || page != null || rn.Block)
                {
                    Finish(false, note + $"; failed load: move held {Keys.MoveHeld}, attack held {Keys.AttackHeld}, page up {BookUp()}, controller kept {page != null}, toasts blocked {rn.Block}");
                    return;
                }
                note += "; failed load: no hold, no page, toasts through";
                // a book that is up, replaced by one whose movie does not load: the old page's movie is gone, so its hold goes too
                OpenBook();
                wait = 0; stage = 14;
                return;
            }
            case 14:
            {
                if (!BookUp()) { if (++wait > 300) Finish(false, note + "; the book did not open before the failed one"); return; }
                if (!Keys.MoveHeld) { Finish(false, note + "; the book is up and the move channel is not held"); return; }
                hud.GetType().GetMethod("ShowChapterBook", Private, null, new[] { typeof(int), typeof(bool), typeof(Ms2.Ui.Hud.ChapterBookController) }, null)
                    .Invoke(hud, new object[] { bookId, false, new NoEntityChapterBook() });
                wait = 0; stage = 15;
                return;
            }
            case 15:
            {
                if (++wait < 5) return;
                if (Keys.MoveHeld || Keys.AttackHeld || BookUp())
                {
                    Finish(false, note + $"; a failed book replaced an open one: move held {Keys.MoveHeld}, attack held {Keys.AttackHeld}, page up {BookUp()}");
                    return;
                }
                note += "; a failed book replacing an open one: the old hold is given back";
                // a popup menu open when the pc dies: the death's close gives the menu's move hold back
                hud.GetType().GetMethod("EnsurePopupMenu", Private).Invoke(hud, null);
                wait = 0; stage = 13;
                return;
            }
            case 13:
            {
                var menu = (Ms2.Ui.Hud.PopupMenuController)hud.GetType().GetField("popupMenu", Private).GetValue(hud);
                if (menu.Host?.Entity == null) { if (++wait > 300) Finish(false, note + "; the popup menu did not load"); return; }
                menu.OpenForMailSender(100f, 100f, "Sender", hudModel_Player());
                if (menu.IsClosed) { Finish(false, note + "; the popup menu did not open"); return; }
                if (!menu.KeysHeld || !Keys.MoveHeld) { Finish(false, note + $"; popup menu open: keys held {menu.KeysHeld}, move channel {Keys.MoveHeld}"); return; }
                hud.GetType().GetMethod("ClosePopupMenuOnDeath", Private).Invoke(hud, null);   // what OnOwnDied runs (mypc.cpp:1354)
                bool free = menu.IsClosed && !menu.KeysHeld && !Keys.MoveHeld;
                Finish(free, note + $"; popup menu open at the death: closed {menu.IsClosed}, move channel {(Keys.MoveHeld ? "still held" : "free")}");
                return;
            }
        }
    }
}
