using Ms2.Ui.Hud;
using Ms2.Ui.Pad;
using Ms2.Ui.Phone;
using NUnit.Framework;

namespace Ms2.Ui.Tests;

/// <summary>A mouse on the drawn window of a scroll, or a finger on its phone page, over the real controller.</summary>
sealed class ScrollHand
{
    public readonly ScrollWindowHost Pc;
    public readonly PhoneScrollHost Page;
    public readonly PhoneHand Finger;
    readonly ScrollDialogController c;

    public ScrollHand(ScrollDialogController controller, BoardLook look, PhoneScreen? on = null, double text = 1)
    {
        c = controller;
        if (look == BoardLook.Desktop) { Pc = new ScrollWindowHost(c); return; }
        Page = new PhoneScrollHost(c, new PhoneScrollWindow(PhoneHand.KitOf(on, text), c.Plan));
        Finger = new PhoneHand(Page.Window);
        Page.Window.Clock = Finger.Clock;
    }

    public ScrollWindowState State => Pc != null ? Pc.Window : Page.Window.State;
    public Ms2.Avm2.Flash.Player Player => Pc?.Player ?? Page.Player;
    public bool Counting => Pc?.Window.Counting ?? Page.Window.Counting;
    public bool Lit => Pc != null ? State.ButtonOn : !Finger.Part(Page.Window.Materials, "use").Off;
    public void Release() { Pc?.Release(); Page?.Release(); }

    public void Run(double seconds)
    {
        if (Finger != null) { Finger.Run(seconds); return; }
        for (double t = 0; t < seconds; t += 1 / 60.0) Pc.Window.Advance(1 / 60.0);
    }

    public void Click(ItemScrollPart part, int index = 0, bool right = false)
    {
        var b = Pc.Window.BoxOf(new(part, index));
        if (right) { Pc.Window.RightDown(b.X + 5, b.Y + 5); Pc.Window.RightUp(b.X + 5, b.Y + 5); }
        else { Pc.Window.MouseDown(b.X + 5, b.Y + 5); Pc.Window.MouseUp(b.X + 5, b.Y + 5); }
    }

    public void Press() { if (Pc != null) Click(ItemScrollPart.Submit); else Finger.Tap(Page.Window.Materials, "use"); }

    /// <summary>Taps an item of the page's list; on the desktop it comes from the bag's own window, by <paramref name="use"/>.</summary>
    public void Pick(long uid, Action<long> use)
    {
        if (Pc != null) { use(uid); return; }
        int i = State.Board.Choices.ToList().FindIndex(s => c.ItemAt(s) == uid);
        Assert.That(i, Is.GreaterThanOrEqualTo(0), $"{uid} is in the list");
        Finger.Tap(Page.Window.Items, "items " + i);
    }

    /// <summary>The pad asks before the scroll is used, stands on no, and one yes uses it once.</summary>
    public void PadAsksOnce(Func<int> sent)
    {
        var f = PadWalk.On(Pc);
        PadWalk.ReachesAll(f);
        PadWalk.CostsNothing(f);
        Assert.That(f.StandOn((int)ItemScrollPart.Submit, 0), Is.True);
        int before = sent();
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, f.Menu.At, sent() - before), Is.EqualTo((true, 0, 0)), "it asks, and stands on no");
        f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 0)), "no");
        f.Act(PadAct.Confirm); f.Move(0, 1); f.Act(PadAct.Confirm);
        Assert.That((f.Menu.Open, sent() - before), Is.EqualTo((false, 1)), "yes");
        f.Act(PadAct.Confirm); f.Act(PadAct.Confirm);
        Assert.That(sent() - before, Is.EqualTo(1), "nothing more while it is out");
    }
}
