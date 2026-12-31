using Ms2.Avm2;
using Ms2.Avm2.Flash;
using Ms2.Ui.Hud;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A window held near an edge, moved a unit at a time, and the pointer of one that goes while the mouse is on its bar.</summary>
public abstract partial class MovablePartsTests
{
    /// <summary>What can be dragged and by which place, the parts of the screen with a rule of their own too. Each game version has every
    /// second one: how it is dragged is not in the data. The main bar stays, and the minimap is opened by its own tests.</summary>
    static bool Dragged(Row r) => r.Moves is not ("none" or "fixed") && r.Controller is not ("MainPlayerInfo" or "Minimap") && Array.IndexOf(Rows, r) % 2 == DataSets.Index % 2;

    /// <summary>
    /// Every window and part is taken slowly over each edge of the screen, into the corners and past another window, there and back, on the
    /// stage of 100 % and of 150 %. The mouse going one way takes it that way or leaves it; it has one place per place of the mouse, which
    /// the frames before the next mouse move do not change, nor does the release.
    /// </summary>
    [Test, GameData]
    public void AWindowHeldNearAnEdgeHasOnePlace([Values] bool large) => Sweep(Dragged, 8, (row, bad) =>
    {
        double sw = large ? LowW : FullW, sh = large ? LowH : FullH, step = large ? 2 / 3.0 : 1;
        if (Grip(() => Open(row, row.Native), out _) is not { } g) return false;     // a part without what it shows; ADragThatIsCutOffIsOver has the windows
        DialogRect other = new((float)(sw * .4), (float)(sh * .35), 210, 160);
        var a = Open(row, row.Native, null, sw, sh, true);
        bool there = false;     // only where it is asked for: a window that leaves its corner is let go by it both ways at once
        a.H.Model.CollectSiblingDialogs = (_, to) => { if (there) to.Add(other); };
        var p = a.H.Player;
        double w = a.C.WindowClampWidth(), h = a.C.WindowClampHeight(), midX = Math.Max(60, (sw - w) / 2), midY = Math.Max(60, (sh - h) / 3);
        (string What, double X, double Y, double ToX, double ToY)[] ways =
        {
            ("the left edge", 30, midY, -8, midY), ("the right edge", sw - w - 30, midY, sw - w + 8, midY),
            ("the top edge", midX, 30, midX, -8), ("the bottom edge", midX, sh - h - 30, midX, sh - h + 8),
            ("the upper left corner", 26, 26, -6, -6), ("the upper right corner", sw - w - 26, 26, sw - w + 6, -6),
            ("the lower left corner", 26, sh - h - 26, -6, sh - h + 6), ("the lower right corner", sw - w - 26, sh - h - 26, sw - w + 6, sh - h + 6),
            ("left of another", other.X - w - 30, other.Y + 20, other.X - w + 30, other.Y + 20),
            ("right of another", other.X + other.Width + 30, other.Y - 20, other.X + other.Width - 30, other.Y - 20),
            ("above another", other.X + 20, other.Y - h - 30, other.X + 20, other.Y - h + 30),
            ("below another", other.X - 20, other.Y + other.Height + 30, other.X - 20, other.Y + other.Height - 30),
        };
        int moves = 0;
        foreach (var way in ways)
        {
            there = way.What.EndsWith("another");
            var from = a.At;
            if (from.X + g.X < 0 || from.X + g.X >= sw || from.Y + g.Y < 0 || from.Y + g.Y >= sh) { a.PutAt((midX, midY)); a.Wait(2); from = a.At; }
            var (mx, my) = (from.X + g.X, from.Y + g.Y);
            p.MouseMove(mx, my); a.Wait(1);
            p.MouseButton(true); a.Wait(1);
            void To(double x, double y) => p.MouseMove(mx + x - from.X, my + y - from.Y);
            To(from.X + 6, from.Y + 6); a.Wait(1);      // some movies begin to go only after the first few units
            To(way.X, way.Y); a.Wait(2);
            double long_ = Math.Max(Math.Abs(way.ToX - way.X), Math.Abs(way.ToY - way.Y));
            int n = (int)Math.Ceiling(long_ / step);
            foreach (bool back in new[] { false, true })
            {
                var last = a.At;
                double dirX = Math.Sign(way.ToX - way.X) * (back ? -1 : 1), dirY = Math.Sign(way.ToY - way.Y) * (back ? -1 : 1);
                for (int i = 1; i <= n && bad.Count < 4; i++, moves++)
                {
                    double t = (back ? n - i : i) / (double)n;
                    To(way.X + (way.ToX - way.X) * t, way.Y + (way.ToY - way.Y) * t);
                    var at = a.At;
                    a.Wait(i % 3);
                    if (Off(a.At, at)) bad.Add($"{way.What}{(back ? ", back" : "")}, step {i}: at {at.X:0.##},{at.Y:0.##} with the mouse move, {a.At.X:0.##},{a.At.Y:0.##} {i % 3} frames later");
                    if ((at.X - last.X) * dirX < -.06 || (at.Y - last.Y) * dirY < -.06 || dirX == 0 && Math.Abs(at.X - last.X) > .06 || dirY == 0 && Math.Abs(at.Y - last.Y) > .06)
                        bad.Add($"{way.What}{(back ? ", back" : "")}, step {i}: from {last.X:0.##},{last.Y:0.##} to {at.X:0.##},{at.Y:0.##} with the mouse going {dirX},{dirY}");
                    last = at;
                }
            }
            To(way.X + (way.ToX - way.X) * .6, way.Y + (way.ToY - way.Y) * .6); a.Wait(1);
            var held = a.At;
            p.MouseButton(false);
            var let = a.At;
            a.Wait(3);
            if (Off(let, held) || Off(a.At, held)) bad.Add($"{way.What}: held at {held.X:0.##},{held.Y:0.##}, let go at {let.X:0.##},{let.Y:0.##}, then {a.At.X:0.##},{a.At.Y:0.##}");
        }
        TestContext.Out.WriteLine($"{row}: {moves} moves");
        return true;
        static bool Off((double X, double Y) a, (double X, double Y) b) => Math.Abs(a.X - b.X) > .06 || Math.Abs(a.Y - b.Y) > .06;
    });

    /// <summary>The pointer is the hand again as soon as the window goes, though the mouse stands still: closed or hidden, with the mouse over
    /// its bar and while it is dragged.</summary>
    [Test, GameData]
    public void NoArrowsAreLeftOfAWindowThatGoes() => Sweep(Dragged, 8, (row, bad) =>
    {
        if (Grip(() => Open(row, row.Native), out _) is not { } g) return false;
        bool arrows = false;
        foreach (bool held in new[] { false, true })
            foreach (string how in new[] { "closed", "hidden" })
            {
                var a = Open(row, row.Native);
                if (a.C.IsClosed) return false;
                var pointer = new MoviePointer(a.H.Player);
                var (x, y) = (a.At.X + g.X, a.At.Y + g.Y);
                a.H.Player.MouseMove(x - 1, y); a.Wait(1);
                a.H.Player.MouseMove(x, y); a.Wait(1);
                if (held) { a.H.Player.MouseButton(true); a.Wait(1); a.H.Player.MouseMove(x + 9, y + 9); a.Wait(1); }
                uint before = pointer.Type;
                if (before != CursorDelegate.Move) continue;
                arrows = true;
                if (how == "closed") { a.C.CloseAtOnce(); a.H.Unload(); }
                else { a.Window?.Reset(); a.H.PointerGone(); a.H.Player.CancelDrag(); }      // as MovieDialog does it, the layer's view being the engine's
                if (pointer.Type != CursorDelegate.Hand) bad.Add($"{how}{(held ? " while it is dragged" : "")}: the pointer stays {pointer.Type}");
            }
        return arrows;
    });

    /// <summary>The game has one pointer for all movies; the parts of this test run beside each other, each with its own.</summary>
    sealed class PointerOfTheThread : ITooltipMovie
    {
        static readonly PointerOfTheThread one = new();
        static ITooltipMovie before;
        static int users;
        [ThreadStatic] static MouseCursorController mine;
        public static MouseCursorController Is
        {
            set
            {
                mine = value;
                lock (one)
                {
                    if (value != null && users++ == 0) (before, UiHost.MouseCursor) = (UiHost.MouseCursor, one);   // parallel-ok: counted under the lock, each thread has its own pointer, the other classes that set it run alone
                    if (value == null && --users == 0) UiHost.MouseCursor = before;   // parallel-ok: counted under the lock, each thread has its own pointer, the other classes that set it run alone
                }
            }
        }
        public void Call(string method, object[] args) => mine?.Call(method, args);
    }

    /// <summary>
    /// The picture of the pointer, not its type: the move cursor has its four arrows in its pressed picture only, so that one stands from the
    /// press to the release, held still and dragged. The events come as on the screen: the cursor's layer hears the press first, then every
    /// other window above and below, each with a mouse move before it.
    /// </summary>
    [Test, GameData]
    public void TheArrowsAreShownFromThePressToTheRelease() => Sweep(Dragged, 8, (row, bad) =>
    {
        if (Grip(() => Open(row, row.Native), out _) is not { } g) return false;
        var beside = Rows.First(r => r.Host == "LootOptionWindowHost" && r.Controller != row.Controller || r.Host == "LearningQuestWindowHost");
        bool arrows = false;
        foreach (bool above in new[] { true, false })
        {
            var a = Open(row, row.Native);
            if (Open(beside, true) is not { } other) { bad.Add("no second window"); return false; }
            other.PutAt((FullW + 500, FullH + 500));    // on the screen, but not under the mouse
            var face = new CursorFace();
            var cursor = new MouseCursorController();
            cursor.Show(face);
            PointerOfTheThread.Is = cursor;
            try
            {
                var players = above ? new[] { other.H.Player, a.H.Player } : new[] { a.H.Player, other.H.Player };
                double x = a.At.X + g.X, y = a.At.Y + g.Y, dir = a.At.X > FullW / 2 ? -1 : 1;
                void To(double tx, double ty) { (x, y) = (tx, ty); foreach (var p in players) p.MouseMove(x, y); Frame(); }
                void Button(bool down)
                {
                    if (down) cursor.MouseDown(); else cursor.MouseUp();
                    foreach (var p in players) { p.MouseMove(x, y); p.MouseButton(down); }
                    Frame();
                }
                void Frame() { a.Wait(1); other.Wait(1); face.Step(); }
                void Shown(string when)
                {
                    if (face.Type != CursorDelegate.Move) return;
                    arrows = true;
                    if (face.Act != CursorFace.Acts.Down) bad.Add($"{(above ? "under" : "over")} another window, {when}: the move cursor is drawn as {face.Act} {face.Frame}, without its arrows");
                }
                void Gone(string when) { if (face.Act == CursorFace.Acts.Down) bad.Add($"{when}: the pressed picture stays"); }
                To(x - dir, y); To(x + dir, y);
                Gone("over the bar");
                Button(true); Shown("pressed");
                for (int i = 0; i < 4; i++) Frame();
                Shown("held still");
                for (int i = 0; i < 4; i++) { To(x + 6 * dir, y + 3); Shown($"dragged, step {i + 1}"); }
                To(x + 160 * dir, y + 60); Shown("dragged fast");
                Button(false); Gone("let go");
                Button(true); Shown("pressed again at once");
                Button(false); Gone("let go again");
            }
            finally { PointerOfTheThread.Is = null; }
        }
        return arrows;
    });

    /// <summary>A window that forgets its place, closed while the mouse holds it, opens in its first place again. The controller is used
    /// again: what the end of the drag noted on it would else stand for a place read from its file, and nothing would place it.</summary>
    [Test, GameData]
    public void AWindowClosedWhileItIsHeldOpensInItsFirstPlace([Values] bool held)
    {
        if (Part != 0) return;
        var row = Rows.Single(r => r.Controller == "HousingPointDialog");
        var g = Grip(() => Open(row, true), out _).Value;
        var a = Open(row, true);
        var home = a.At;
        a.H.Player.MouseMove(home.X + g.X, home.Y + g.Y); a.Wait(1);
        a.H.Player.MouseButton(true); a.Wait(1);
        a.H.Player.MouseMove(home.X + g.X + 90, home.Y + g.Y + 70); a.Wait(1);
        Assert.That(a.At, Is.Not.EqualTo(home), "it is dragged");
        if (!held) { a.H.Player.MouseButton(false); a.Wait(1); }
        a.C.CloseAtOnce();
        a.H.Unload();
        var host = Host(row.Host, a.C);
        var player = host.Player;
        (player.StageW, player.StageH) = (FullW, FullH);
        var b = new Shown { Window = host as NativeWindowHost, H = new UiHost(player, a.C, a.H.Model) { Folder = a.H.Folder, ClientStageW = FullW, ClientStageH = FullH } };
        b.H.Load();
        b.Wait(30);
        Assert.That(b.At, Is.EqualTo(home));
    }
}
