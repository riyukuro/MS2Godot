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

    /// <summary>Nothing the mouse goes over costs memory once it has been there, but for the tooltips.</summary>
    public static void RestCostsNothing(RewardWindow w)
    {
        void Frames() { for (int i = 0; i < 200; i++) w.Advance(1 / 60.0); }
        Frames();
        Assert.That(Alloc.Least(Frames), Is.Zero);
        Assert.That(w.Counting, Is.False);
    }
}
