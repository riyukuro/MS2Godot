using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Ms2.Net.Packets;
using Ms2.Ui;
using Ms2.Ui.Hud;
using Ms2.Ui.Phone;
using Ms2Godot.Ui;
using Ms2Godot.Ui.Native;

namespace Ms2Godot.Tests;

/// <summary>Display check (res://tests/phone_revival.tscn, args as <see cref="WindowDriver"/>; the density and the safe edges come from
/// MS2_TOUCH_DPI and MS2_TOUCH_SAFE): the card a dead player picks the way back in with a finger, measured in each state and pressed.</summary>
public partial class PhoneRevivalCheck : Node
{
    public override void _Ready() => WindowDriver.Start(this, new PhoneRevivalDriver { Name = "PhoneRevivalDriver" }, "3120x1440");
}

public partial class PhoneRevivalDriver : RevivalDriver
{
    protected override string Title => "phone revival";
    protected override bool Fingers => true;
    protected override bool IsCard => true;
    PhoneRevivalCanvas Canvas => Movie?.View?.Native as PhoneRevivalCanvas;
    PhoneRevivalWindow Win => Canvas?.Window;

    async Task Forms(params (string Name, Action How)[] forms)
    {
        foreach (var (name, how) in forms)
        {
            Open(how);
            await Seconds(0.6);
            Check(Win != null, "the phone's card opens");
            if (Win == null) return;
            HeldAhead(Movie);
            foreach (var missing in Canvas.Set.Art.Missing) Check(false, "no picture for " + missing);
            await Look(name, Win, Canvas.Set);
            var (box, m) = (Win.Card.Box, Win.M);
            GD.Print($"   {name}: card {box}");
            Check(!Win.Card.Hidden && box.X >= m.SafeLeft && box.Right <= m.SafeRight && box.Y >= m.SafeTop && box.Bottom <= m.SafeBottom, $"{name}: the card {box} is on the screen");
            Dialog.Close();
            await Seconds(0.2);
        }
    }

    /// <summary>The pictures of all these windows are made anew for another screen before one of them is opened, and not while the
    /// original windows are the chosen ones. The text size needs none.</summary>
    async Task Follows()
    {
        const double look = 1.6;        // two looks and their delay
        var (window, edges, text) = (GetWindow(), TouchDisplay.TestSafe, Settings.TextSize);
        Check(PhoneUi.Ahead(window), "the pictures are those of this screen");
        Settings.TextSize = text == 100 ? 130 : 100;
        await Seconds(look);
        Check(PhoneUi.Ahead(window) && !PhoneUi.Working, "another text size makes no pictures");
        Settings.TextSize = text;
        TouchDisplay.TestSafe = edges + new Vector4(60, 0, 0, 40);      // the system's bar comes, the size stays
        await Seconds(look);
        Check(PhoneUi.Ahead(window), "other safe edges: the pictures are made without a window that asks for them");
        TouchDisplay.TestSafe = edges + new Vector4(90, 0, 0, 0);
        await Seconds(0.1);
        TouchDisplay.TestSafe = edges;                                  // twice in a row, the last one counts
        await Seconds(look);
        Check(PhoneUi.Ahead(window), "back again: the pictures of the last screen");
        Settings.OriginalInventory = true;
        TouchDisplay.TestSafe = edges + new Vector4(60, 0, 0, 0);
        await Seconds(look);
        Check(!PhoneUi.Ahead(window), "with the original windows none are made");
        Settings.OriginalInventory = false;
        await Seconds(look);
        Check(PhoneUi.Ahead(window), "and with the option off they are");
        TouchDisplay.TestSafe = edges;
        await Seconds(look);
        await Pictures();
    }

    protected override async Task Walk()
    {
        await Seconds(5);       // the name of the map stands over every window for a while
        Quiet();
        foreach (var _ in ScriptsAhead.Steps(true)) { }
        await Pictures();
        await Follows();
        await Cost(() => Open(Meso), () => Dialog.Close());
        await LeavesNothing("revival", () => { Open(Meso); return Dialog; }, () => Dialog.Close());
        await Forms(("meso", Meso), ("merat", Merat), ("coupon", WithCoupon), ("free", FreeOnly));
        if (Fails > 0 && Win == null) return;
        Open(Meso);
        Call("OpenAutoRevive", 120000);
        await Seconds(0.8);
        await Tap(Win, Win.Card, "free", 2);
        Check(MessageBoxQueue.Current() != null, "a way back to another map asks first");
        Went("and two taps send nothing");
        await Shot("asks the way");
        await Press(Key.Escape);
        await Seconds(0.4);
        Check(MessageBoxQueue.IsIdle && RevivalOpen, "Back is no");
        Went("and sends nothing");
        await Tap(Win, Win.Card, "free");
        await Seconds(0.5);
        await Press(Key.Enter);
        await Seconds(0.4);
        Went("yes is one way back", new RevivalRequest(0));
        await Look("waits", Win, Canvas.Set);
        await Tap(Win, Win.Card, "paid");
        Went("the other button waits too", new RevivalRequest(0));
        hud.Escape();
        await Seconds(0.3);
        Check(RevivalOpen, "Back does not take the ways back away");
        if (hud.SystemMenuOpen) hud.Escape();       // it opened the menu instead
        await Until(() => !hud.SystemMenuOpen && !Win.Counting && Win.State.Takes(1) && Win.State.Takes(2), 15);
        Check(!hud.SystemMenuOpen && Win.State.Takes(2), "without an answer both ways can be asked for again");
        await Rests(Canvas, () => Win.Dirty);
        hud.Escape();
        if (!hud.SystemMenuOpen) hud.Escape();      // the first one took a tooltip away
        await Seconds(0.6);
        Check(hud.SystemMenuOpen && RevivalOpen, "the menu opens for a dead player");
        await Shot("menu over it");
        hud.Escape();
        Check(await Until(() => !hud.SystemMenuOpen) && RevivalOpen, "and goes again, the card stays");
        await Switch();
        Check(Win != null, "the card is back");
        Dialog.Close();
        Open(Here);
        await Seconds(0.5);
        await Tap(Win, Win.Card, "free", 2);
        Went("two taps are one way back", new RevivalRequest(0));
        Dialog.Close();
        Open(Meso);
        await Seconds(0.5);
        await Tap(Win, Win.Card, "paid", 2);
        Went("two taps pay once", new RevivalRequest(2));
        Dialog.Close();
        Open(Merat);
        await Seconds(0.5);
        await Tap(Win, Win.Card, "paid", 2);
        Check(MessageBoxQueue.Current() != null, "merat asks first");
        Went("and a double tap pays nothing");
        await Shot("asks");
        await Press(Key.Escape);
        await Seconds(0.4);
        Check(MessageBoxQueue.IsIdle, "Back is no");
        Went("and pays nothing");
        Dialog.Close();
        Open(WithCoupon);
        await Seconds(0.5);
        bool had = Win.State.CouponOn;
        await Tap(Win, Win.Card, "coupon");
        Check(Win.State.CouponOn != had && Dialog.CouponSelected != had, "a tap turns the coupon");
        await Look("turned", Win, Canvas.Set);
        await Tap(Win, Win.Card, "coupon");
        await Tap(Win, Win.Card, "paid", 2);
        Went("one coupon", new RevivalRequest(1, true));
        Dialog.Close();
        Auto.Close();
        Call("OpenAutoRevive", 9000);
        await Seconds(0.8);
        await ShotAt("countdown");
        Auto.Close();
        await Seconds(0.2);
    }

    protected override Task Looks()
    {
        Quiet();        // the name of the map, which every language's new HUD shows again
        return Forms(("meso", Meso), ("coupon", WithCoupon));
    }
}
