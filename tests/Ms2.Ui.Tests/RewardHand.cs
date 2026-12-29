using Ms2.Avm2;
using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A mouse and a pad on the drawn window of a reward box.</summary>
static class RewardHand
{
    public static void Click(RewardWindow w, RewardHit part, bool shift = false)
    {
        if (part.Part == RewardPart.Tile && w.List != null) for (int n = 0; n < 100 && !Seen(w, part); n++) w.List.MoveTo(w.List.First + (w.BoxOf(part).Y < w.List.Y ? -1 : 1));
        var b = w.BoxOf(part);
        Assert.That(w.HitTest(b.X + b.Width / 2, b.Y + b.Height / 2), Is.EqualTo(part), "the part is where it says");
        w.MouseDown(b.X + b.Width / 2, b.Y + b.Height / 2);
        w.MouseUp(b.X + b.Width / 2, b.Y + b.Height / 2, shift);
    }

    static bool Seen(RewardWindow w, RewardHit part) => w.BoxOf(part) is var b && b.Y >= w.List.Y && b.Y + b.Height <= w.List.Y + 2 * w.List.Arrow + w.List.Track + 1;

    /// <summary>The pad's button asks first and stands on no; one yes does it once, and nothing happens after that.</summary>
    public static void PadAsksOnce(IPadWindow host, int index, Func<int> sent)
    {
        var f = PadWalk.On(host);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)RewardPart.Button, index), Is.True);
        int before = sent();
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At, sent() - before), Is.EqualTo((true, 0, 0)), "it asks, and stands on no");
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 0)), "no");
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 1)), "yes");
        f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(sent() - before, Is.EqualTo(1), "nothing more after it");
    }

    sealed class Folder : ICharacterFolder
    {
        public readonly Dictionary<string, string> Files = new();
        public string Read(string file) => Files.GetValueOrDefault(file);
        public void Write(string file, string text) => Files[file] = text;
    }

    /// <summary>The window follows the mouse by its title bar and its place is written; the movie opens at it, and the phone's page stands
    /// at the corner without writing it over.</summary>
    public static void BarKeepsThePlace(RewardWindow w, Func<UiHost> host, UiController c, Action<BoardLook> look)
    {
        var folder = new Folder();
        UiHost Hold() { var h = host(); (h.Folder, h.ClientStageW, h.ClientStageH) = (folder, 1280, 720); return h; }
        (double X, double Y) At() => (Rt.ToNumber(host().Get(host().Entity, "x")), Rt.ToNumber(host().Get(host().Entity, "y")));
        void IsAt((double X, double Y) place, string why) =>
            Assert.That((At().X, At().Y), Is.EqualTo(place).Using<(double X, double Y)>((a, b) => Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01), why);
        var p = Hold().Player;
        p.AltKeyDown = true; // no snapping to an edge
        host().Invoke(host().Entity, "stopTweens"); // it stands at its place
        var from = At();
        var (x, y) = (w.BarAt.X + 40, w.BarAt.Y + w.BarAt.Height / 2);
        Assert.That(w.HitTest(x, y).Part, Is.EqualTo(RewardPart.Bar));
        p.MouseMove(from.X + x, from.Y + y);
        w.MouseDown(x, y);
        p.MouseMove(from.X + x - 60, from.Y + y + 60);
        w.MouseUp(x, y);
        var to = At();
        IsAt((from.X - 60, from.Y + 60), "it follows the mouse");
        p.MouseMove(from.X + x + 90, from.Y + y);
        IsAt(to, "and stays where it was let go");
        Assert.That(folder.Files, Has.Count.EqualTo(1));
        string written = folder.Files.Values.First();

        look(BoardLook.Movie);
        Hold();
        c.LoadTransform();
        IsAt(to, "the movie opens where the window was put");
        look(BoardLook.Phone);
        Hold();
        host().Invoke(host().Entity, "stopTweens"); // the page has no bar: its opening motion is not ended by a stored place
        c.LoadTransform();
        c.SaveTransform();
        IsAt((0, 0), "the page fills the screen");
        Assert.That(folder.Files.Values.First(), Is.EqualTo(written), "and leaves the place alone");
    }

    /// <summary>Nothing the mouse goes over costs memory once it has been there, but for the tooltips.</summary>
    public static void RestCostsNothing(RewardWindow w)
    {
        void Frames() { for (int i = 0; i < 200; i++) w.Advance(1 / 60.0); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
        Assert.That(w.Counting, Is.False);
    }
}
